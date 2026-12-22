//! Reads the battery levels of wireless devices with BatteryHub's drivers and hands them to the app: one
//! command per line on stdin, one line of JSON per command on stdout.
//!
//! | command | what it does | reply |
//! |---|---|---|
//! | `info` | | protocol, version, BatteryHub commit, supported device families |
//! | `read` | asks every device | every device to show |
//! | `rescan` | the same, and looks for paired devices again | every device to show |
//! | `quick` | asks the devices whose state changes soon | every device to show |
//!
//! It keeps running between reads, because the drivers remember when they last asked a device (some headsets drop
//! their radio link when they are asked too often) and what it answered. It ends when stdin closes, so it never
//! outlives the app. No network, no settings, no window.
#![cfg_attr(not(windows), allow(dead_code))]

mod memory;
mod reply;
mod skipped;

#[cfg(windows)]
mod devices;

#[cfg(test)]
mod families;
#[cfg(test)]
mod version;

#[cfg(windows)]
fn main() {
    use std::io::Write;

    let mut reader = devices::Reader::new();
    let mut output = std::io::stdout().lock();
    for line in std::io::stdin().lines() {
        let Ok(line) = line else { break };
        let reply = answer(&mut reader, line.trim())
            .unwrap_or_else(|error| to_json(&reply::Failed { error }).unwrap_or_default());
        if writeln!(output, "{reply}").and_then(|()| output.flush()).is_err() {
            break; // the app is gone
        }
    }
}

#[cfg(not(windows))]
fn main() {
    eprintln!("The device drivers need Windows.");
    std::process::exit(1);
}

#[cfg(windows)]
fn answer(reader: &mut devices::Reader, command: &str) -> Result<String, String> {
    let read: fn(&mut devices::Reader) = match command {
        "info" => return to_json(&info()),
        "read" => |reader| reader.read(false),
        "rescan" => |reader| reader.read(true),
        "quick" => devices::Reader::read_quick,
        _ => return Err(format!("unknown command {command:?}")),
    };
    // A driver that panics costs this read, not the process.
    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| read(reader)))
        .map_err(|_| "a driver failed".to_string())?;
    to_json(&reply::Read { devices: reader.devices() })
}

#[cfg(windows)]
fn info() -> reply::Info {
    let families = include_str!(concat!(env!("OUT_DIR"), "/families.json"));
    reply::Info {
        protocol: reply::PROTOCOL,
        version: env!("DEVICES_VERSION"),
        commit: env!("DEVICES_COMMIT"),
        families: serde_json::value::RawValue::from_string(families.into()).expect("written by build.rs"),
    }
}

#[cfg(windows)]
fn to_json(reply: &impl serde::Serialize) -> Result<String, String> {
    serde_json::to_string(reply).map_err(|error| error.to_string())
}
