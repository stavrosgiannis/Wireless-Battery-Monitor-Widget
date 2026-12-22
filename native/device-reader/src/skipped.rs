//! Receivers that BatteryHub switches to another mode for every read (remote mode, a bootloader) and back. This
//! app only sends plain queries, so it leaves them alone, and its search says so (see families.rs).

pub type Hardware = (u16, u16);

pub const SWITCHED_FOR_A_READ: [Hardware; 9] = [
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
