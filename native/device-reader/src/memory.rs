//! What is shown between two reads: a device that does not answer once is not gone.
use std::time::{Duration, Instant};

use crate::reply::Device;

/// One device of a read. `S` is BatteryHub's own status, which decides whether a silent device stays.
pub struct Seen<S> {
    pub device: Device,
    /// False: its receiver says that the device is off or out of reach.
    pub connected: bool,
    pub asleep: bool,
    /// Worth reading again within seconds (see devices.rs).
    pub changes_soon: bool,
    pub status: S,
}

struct Known<S> {
    seen: Seen<S>,
    answered: Instant,
}

pub struct Memory<S>(Vec<Known<S>>);

impl<S> Memory<S> {
    pub const fn new() -> Self {
        Self(Vec::new())
    }

    /// Takes in a read. `asked` tells which known devices it asked; `same_link` whether two of them are read
    /// through the same receiver; `stays` whether a device that has been silent for this long is still shown.
    pub fn update(
        &mut self,
        now: Instant,
        read: Vec<Seen<S>>,
        asked: impl Fn(&S) -> bool,
        same_link: impl Fn(&S, &S) -> bool,
        stays: impl Fn(&S, Duration) -> bool,
    ) {
        let mut known = std::mem::take(&mut self.0);
        let mut next: Vec<Known<S>> = Vec::with_capacity(read.len());
        // A sleeping device can come back under another key, so its receiver's word counts for its kind.
        let is_off = |old: &Seen<S>| {
            read.iter().any(|s| !s.connected && s.device.kind == old.device.kind && same_link(&s.status, &old.status))
        };
        known.retain(|k| {
            let answered = read.iter().any(|s| s.device.key == k.seen.device.key);
            answered
                || !asked(&k.seen.status)
                || (k.seen.connected && !is_off(&k.seen) && stays(&k.seen.status, now - k.answered))
        });
        for mut seen in read {
            let old = known.iter().position(|k| k.seen.device.key == seen.device.key).map(|i| known.swap_remove(i));
            if seen.device.percent.is_none()
                && let Some(old) = old
            {
                seen.device.percent = old.seen.device.percent;
            }
            next.push(Known { seen, answered: now });
        }
        next.append(&mut known);
        self.0 = next;
    }

    /// Devices that are off are not shown, nor are sleeping ones that never told a level.
    pub fn shown(&self) -> Vec<&Device> {
        self.0
            .iter()
            .filter(|k| k.seen.connected && (!k.seen.asleep || k.seen.device.percent.is_some()))
            .map(|k| &k.seen.device)
            .collect()
    }

    pub fn changing_soon(&self) -> impl Iterator<Item = &S> {
        self.0.iter().filter(|k| k.seen.changes_soon).map(|k| &k.seen.status)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::reply::{Connection, Kind};

    /// Stands for BatteryHub's status: the receiver it is read through.
    type Receiver = u16;

    fn seen(key: &str, percent: Option<u8>, receiver: Receiver) -> Seen<Receiver> {
        let device = Device {
            key: key.into(),
            name: key.into(),
            kind: Kind::Mouse,
            connection: Connection::Receiver,
            percent,
            charging: false,
            dock: None,
            case: None,
        };
        Seen { device, connected: true, asleep: false, changes_soon: false, status: receiver }
    }

    fn off(key: &str, receiver: Receiver) -> Seen<Receiver> {
        Seen { connected: false, changes_soon: true, ..seen(key, None, receiver) }
    }

    struct Test {
        memory: Memory<Receiver>,
        start: Instant,
    }

    impl Test {
        fn new() -> Self {
            Self { memory: Memory::new(), start: Instant::now() }
        }

        /// A full read `at` seconds after the start; silent devices stay for a minute.
        fn read(&mut self, at: u64, read: Vec<Seen<Receiver>>) -> Vec<(String, Option<u8>)> {
            self.read_some(at, read, |_| true)
        }

        fn read_some(
            &mut self,
            at: u64,
            read: Vec<Seen<Receiver>>,
            asked: impl Fn(&Receiver) -> bool,
        ) -> Vec<(String, Option<u8>)> {
            let now = self.start + Duration::from_secs(at);
            self.memory.update(now, read, asked, |a, b| a == b, |_, silent| silent < Duration::from_secs(60));
            let mut shown: Vec<_> = self.memory.shown().iter().map(|d| (d.key.clone(), d.percent)).collect();
            shown.sort();
            shown
        }
    }

    fn list(devices: &[(&str, Option<u8>)]) -> Vec<(String, Option<u8>)> {
        devices.iter().map(|(key, percent)| ((*key).into(), *percent)).collect()
    }

    #[test]
    fn a_silent_device_stays_for_a_while() {
        let mut t = Test::new();
        assert_eq!(t.read(0, vec![seen("a", Some(80), 1)]), list(&[("a", Some(80))]));
        assert_eq!(t.read(50, vec![]), list(&[("a", Some(80))]));
        assert_eq!(t.read(61, vec![]), list(&[]), "counted from its last answer");
    }

    #[test]
    fn an_unknown_level_keeps_the_last_one() {
        let mut t = Test::new();
        t.read(0, vec![seen("a", Some(80), 1)]);
        assert_eq!(t.read(60, vec![seen("a", None, 1)]), list(&[("a", Some(80))]));
        assert_eq!(t.read(120, vec![seen("a", Some(79), 1)]), list(&[("a", Some(79))]));
    }

    #[test]
    fn a_device_that_is_off_is_hidden_at_once_but_read_again_soon() {
        let mut t = Test::new();
        t.read(0, vec![seen("a", Some(80), 1)]);
        assert_eq!(t.read(10, vec![off("a", 1)]), list(&[]));
        assert_eq!(t.memory.changing_soon().collect::<Vec<_>>(), [&1]);
        assert_eq!(t.read(20, vec![seen("a", Some(80), 1)]), list(&[("a", Some(80))]));
        assert_eq!(t.memory.changing_soon().count(), 0);
    }

    #[test]
    fn a_receiver_can_report_its_device_off_under_another_key() {
        let mut t = Test::new();
        t.read(0, vec![seen("unit", Some(80), 1), seen("other", Some(50), 2)]);
        assert_eq!(t.read(10, vec![off("slot", 1)]), list(&[("other", Some(50))]));
        assert_eq!(
            t.read(20, vec![seen("unit", Some(80), 1), seen("other", Some(50), 2)]),
            list(&[("other", Some(50)), ("unit", Some(80))])
        );
        assert_eq!(t.memory.changing_soon().count(), 0, "the slot is forgotten when the device is back");
    }

    #[test]
    fn a_quick_read_leaves_the_devices_it_did_not_ask() {
        let mut t = Test::new();
        t.read(0, vec![seen("a", Some(80), 1), seen("b", Some(50), 2)]);
        let shown = t.read_some(100, vec![seen("b", Some(49), 2)], |receiver| *receiver == 2);
        assert_eq!(shown, list(&[("a", Some(80)), ("b", Some(49))]));
        assert_eq!(t.read_some(200, vec![], |receiver| *receiver == 2), list(&[("a", Some(80))]));
    }

    #[test]
    fn a_sleeping_device_is_shown_once_its_level_is_known() {
        let asleep = || Seen { asleep: true, ..seen("a", None, 1) };
        let mut t = Test::new();
        assert_eq!(t.read(0, vec![asleep()]), list(&[]));
        t.read(10, vec![seen("a", Some(80), 1)]);
        assert_eq!(t.read(20, vec![asleep()]), list(&[("a", Some(80))]));
    }

    #[test]
    fn an_awake_device_without_a_level_is_shown() {
        assert_eq!(Test::new().read(0, vec![seen("a", None, 1)]), list(&[("a", None)]));
    }
}
