//! The reply lines the app reads. A change that an older app could not read raises [`PROTOCOL`]; the app only
//! downloads device states with the protocol it knows.
use serde::Serialize;

pub const PROTOCOL: u32 = 1;

/// Reply to `info`.
#[derive(Serialize)]
pub struct Info {
    pub protocol: u32,
    pub version: &'static str,
    pub commit: &'static str,
    /// The supported device families, see families.rs.
    pub families: Box<serde_json::value::RawValue>,
}

/// Reply to every reading command: all devices to show, whatever the command read.
#[derive(Serialize)]
pub struct Read<'a> {
    pub devices: Vec<&'a Device>,
}

#[derive(Serialize)]
pub struct Failed {
    pub error: String,
}

#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct Device {
    /// The same for the same device on every read.
    pub key: String,
    pub name: String,
    pub kind: Kind,
    pub connection: Connection,
    /// None: connected, but the level is not known.
    pub percent: Option<u8>,
    pub charging: bool,
    /// The spare battery in the device's charging dock.
    pub dock: Option<Battery>,
    /// The charging case of earbuds.
    pub case: Option<Battery>,
}

#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct Battery {
    pub percent: u8,
    /// None: the device does not tell.
    pub charging: Option<bool>,
}

#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Kind {
    Mouse,
    Keyboard,
    Headphones,
    Gamepad,
    Phone,
    Other,
}

#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Connection {
    Bluetooth,
    Receiver,
    Station,
    Cable,
}

impl Connection {
    /// From BatteryHub's connection text ("2.4 GHz receiver", "USB cable", "Xbox Wireless / Bluetooth", …).
    /// `on_bluetooth`: its HID link is a Bluetooth one, for the text that leaves it open ("USB / Bluetooth").
    pub fn from_text(via: &str, on_bluetooth: bool) -> Self {
        let via = via.to_ascii_lowercase();
        if on_bluetooth || (via.contains("bluetooth") && !via.contains("usb")) {
            Self::Bluetooth
        } else if via.contains("base station") {
            Self::Station
        } else if via.contains("receiver")
            || via.contains("dongle")
            || via.contains("adapter")
            || via.contains("wireless")
        {
            Self::Receiver
        } else if via.contains("usb") || via.contains("cable") || via.contains("wired") {
            Self::Cable
        } else {
            Self::Receiver
        }
    }
}

/// BatteryHub writes -1 for an unknown level.
pub fn percent(level: i32) -> Option<u8> {
    u8::try_from(level).ok().filter(|p| *p <= 100)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn levels_outside_0_to_100_are_unknown() {
        assert_eq!([-1, 0, 100, 101, 999].map(percent), [None, Some(0), Some(100), None, None]);
    }

    #[test]
    fn connection_from_batteryhubs_texts() {
        use Connection::*;
        for (via, connection) in [
            ("2.4 GHz receiver", Receiver),
            ("Logitech receiver", Receiver),
            ("2.4 GHz dongle", Receiver),
            ("Wireless adapter", Receiver),
            ("Xbox Wireless", Receiver),
            ("Jabra Link 390", Receiver),
            ("USB base station", Station),
            ("USB cable", Cable),
            ("USB / Bluetooth", Cable),
            ("Bluetooth", Bluetooth),
            ("Xbox Wireless / Bluetooth", Bluetooth),
        ] {
            assert_eq!(Connection::from_text(via, false), connection, "{via}");
        }
        assert_eq!(Connection::from_text("USB / Bluetooth", true), Bluetooth);
    }

    #[test]
    fn devices_look_the_way_the_app_reads_them() {
        let device = Device {
            key: "k".into(),
            name: "Arctis".into(),
            kind: Kind::Headphones,
            connection: Connection::Station,
            percent: Some(7),
            charging: false,
            dock: Some(Battery { percent: 100, charging: None }),
            case: None,
        };
        assert_eq!(
            serde_json::to_string(&Read { devices: vec![&device] }).unwrap(),
            concat!(
                r#"{"devices":[{"key":"k","name":"Arctis","kind":"headphones","connection":"station","percent":7,"#,
                r#""charging":false,"dock":{"percent":100,"charging":null},"case":null}]}"#
            )
        );
    }
}
