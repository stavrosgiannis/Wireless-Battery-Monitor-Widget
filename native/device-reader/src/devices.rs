//! The reads, all through BatteryHub's public functions.
use std::time::{Duration, Instant};

use batteryhub::device::{self, Missing, PollContext};
use batteryhub::quiet::InputWatch;
use batteryhub::{DeviceKind, DeviceStatus, drivers, hid};
use windows::Win32::System::SystemInformation::GetTickCount;
use windows::Win32::System::WinRT::{RO_INIT_MULTITHREADED, RoInitialize};
use windows::Win32::UI::Input::KeyboardAndMouse::{GetLastInputInfo, LASTINPUTINFO};

use crate::memory::{Memory, Seen};
use crate::reply::{Battery, Connection, Device, Kind, percent};

type Hardware = (u16, u16);

/// Receivers that BatteryHub switches to another mode for every read (remote mode, a bootloader) and back.
/// This app only sends plain queries, so they are left alone.
const SWITCHED_FOR_A_READ: [Hardware; 9] = [
    (0x1532, 0x0555), // Razer BlackShark V2 Pro (2023)
    (0x1532, 0x0A49), // Razer BlackShark V2 Pro (Xbox)
    (0x1532, 0x1014), // Razer BlackShark V2 Pro (PlayStation)
    (0x1532, 0x054E), // Razer Barracuda X (2022)
    (0x1532, 0x0550),
    (0x1532, 0x0552),
    (0x1532, 0x053A), // Razer Barracuda Pro
    (0x1532, 0x053C), // Razer Barracuda
    (0x046D, 0x0ACB), // Logitech G435, older receiver
];

/// How long a device may be silent before it is gone, as in BatteryHub's own program (some keep more, see
/// `DeviceStatus::grace_sec`).
const MIN_GRACE_SEC: u64 = 150;

pub struct Reader {
    memory: Memory<DeviceStatus>,
    input: InputWatch,
}

impl Reader {
    /// Call on the thread that reads: the Bluetooth and controller drivers use WinRT, which needs it in the
    /// multithreaded apartment.
    pub fn new() -> Self {
        let _ = unsafe { RoInitialize(RO_INIT_MULTITHREADED) };
        // The connection texts are read as English (`Connection::from_text`).
        batteryhub::i18n::set_language("en");
        Self { memory: Memory::new(), input: InputWatch::default() }
    }

    pub fn devices(&self) -> Vec<&Device> {
        self.memory.shown()
    }

    /// Asks every device; takes a second or two. `rescan`: also looks for paired Bluetooth devices again.
    pub fn read(&mut self, rescan: bool) {
        self.mind_the_idle_timer();
        if rescan {
            drivers::bluetooth::forget_paired();
        }
        device::poll_hardware(&[]); // asks nothing, only brings BatteryHub's list of HID devices up to date
        let found = if SWITCHED_FOR_A_READ.iter().any(|&id| device::hid_present(id)) {
            read_without_switched()
        } else {
            device::poll_devices(false)
        };
        self.remember(found, |_| true);
    }

    /// Asks only the devices whose state changes soon: cheap enough for every few seconds, and nothing at all when
    /// there are none.
    pub fn read_quick(&mut self) {
        let mut hardware: Vec<Hardware> = self.memory.changing_soon().filter_map(|status| status.hw).collect();
        hardware.sort_unstable();
        hardware.dedup();
        if hardware.is_empty() {
            return;
        }
        let found = device::poll_hardware(&hardware);
        self.remember(found, |status| status.hw.is_some_and(|id| hardware.contains(&id)));
    }

    fn remember(&mut self, found: Vec<DeviceStatus>, asked: impl Fn(&DeviceStatus) -> bool) {
        self.memory.update(
            Instant::now(),
            found.into_iter().map(seen).collect(),
            asked,
            |a, b| a.hw.is_some() && a.hw == b.hw,
            stays,
        );
    }

    /// The answers of a few devices count as input. BatteryHub leaves them alone while nobody is at the PC, or the
    /// reads would keep it awake; this tells it so, the way its own program does.
    fn mind_the_idle_timer(&mut self) {
        let mut last = LASTINPUTINFO { cbSize: size_of::<LASTINPUTINFO>() as u32, dwTime: 0 };
        if unsafe { GetLastInputInfo(&mut last) }.as_bool() {
            device::set_quiet(self.input.settle(last.dwTime.into()));
            self.input.read_started(unsafe { GetTickCount() }.into());
        }
    }
}

/// A full read asks whatever is plugged in, so with one of the switched receivers present the others are read by
/// id, and what has no id one by one.
fn read_without_switched() -> Vec<DeviceStatus> {
    let mut hardware: Vec<Hardware> = hid::enum_hid().iter().map(|c| (c.vid, c.pid)).collect();
    hardware.sort_unstable();
    hardware.dedup();
    hardware.retain(|id| !SWITCHED_FOR_A_READ.contains(id));
    let mut found = device::poll_hardware(&hardware);
    let mut rest = PollContext::default();
    drivers::airpods::poll(&mut rest);
    drivers::bluetooth::poll(&mut rest);
    drivers::xinput::poll(&mut rest);
    batteryhub::ble::stop_watcher(); // as after every full read: it wakes the process for each device nearby
    found.append(&mut rest.out);
    found
}

fn stays(status: &DeviceStatus, silent: Duration) -> bool {
    let present = device::hid_device_present(status);
    let missing = device::missing_device(status.hw, present, status.grace_sec, silent.as_secs(), MIN_GRACE_SEC);
    !matches!(missing, Missing::Remove)
}

fn seen(status: DeviceStatus) -> Seen<DeviceStatus> {
    Seen {
        device: Device {
            key: status.key.clone(),
            name: status.name.clone(),
            kind: kind(status.kind),
            connection: Connection::from_text(&status.via, is_on_bluetooth(&status)),
            percent: percent(status.percent),
            charging: status.charging || status.full,
            dock: status.dock_percent.and_then(percent).map(|percent| Battery { percent, charging: None }),
            case: status.buds.as_ref().and_then(|buds| buds.case).and_then(|(level, charging)| {
                percent(level).map(|percent| Battery { percent, charging: Some(charging) })
            }),
        },
        connected: status.connected,
        asleep: status.asleep || status.awaiting_report,
        changes_soon: status.hw.is_some_and(|hardware| changes_soon(&status, hardware)),
        status,
    }
}

/// The choice of BatteryHub's own program for its quick reads: headsets (switched on and off behind a receiver
/// that stays), devices that are asleep or off, and receivers that report charging late.
fn changes_soon(status: &DeviceStatus, (vid, pid): Hardware) -> bool {
    let soon = !status.connected
        || status.asleep
        || status.awaiting_report
        || matches!(status.kind, DeviceKind::Headset | DeviceKind::Earbuds)
        || drivers::mchose_modern::is_receiver(vid, pid)
        || drivers::rapoo::is_live_listener(vid, pid);
    soon && !device::answers_as_input(vid, pid)
}

/// By the Bluetooth service in the path of its HID collections (HID over GATT, HID classic).
fn is_on_bluetooth(status: &DeviceStatus) -> bool {
    status.hw.is_some_and(|(vid, pid)| {
        device::colls_of(vid, pid).iter().any(|c| {
            let path = c.path.to_ascii_lowercase();
            path.contains("{00001812-") || path.contains("{00001124-")
        })
    })
}

fn kind(kind: DeviceKind) -> Kind {
    match kind {
        DeviceKind::Mouse => Kind::Mouse,
        DeviceKind::Keyboard => Kind::Keyboard,
        DeviceKind::Headset | DeviceKind::Earbuds => Kind::Headphones,
        DeviceKind::Gamepad => Kind::Gamepad,
        DeviceKind::Phone => Kind::Phone,
        _ => Kind::Other,
    }
}
