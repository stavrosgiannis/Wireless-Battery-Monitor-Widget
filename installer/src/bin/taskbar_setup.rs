//! Wireless Battery Monitor setup: install, update, reinstall, downgrade or uninstall the taskbar
//! edition, with a window, or silently with /S.
#![windows_subsystem = "windows"]

#[path = "../setup.rs"]
mod setup;
#[path = "../version1.rs"]
mod version1;
#[path = "../window.rs"]
mod window;

const PAYLOAD: &[u8] = include_bytes!(concat!(env!("BH_PAYLOAD_DIR"), "/wireless-battery-monitor.exe"));

fn main() {
    let ed = batteryhub::install::TASKBAR;
    let o = setup::parse_opts(std::env::args().skip(1));
    // The language chosen in the program, else Windows' own.
    batteryhub::i18n::set_language(&batteryhub::util::reg_get_string(ed.settings_key, "Language").unwrap_or_default());
    let args: Vec<String> = std::env::args().skip(1).collect();
    if let Some(code) = version1::run(&ed, PAYLOAD, &args) {
        std::process::exit(code);
    }
    let code = if o.silent { setup::run_silent(&ed, PAYLOAD, &o) } else { window::run(ed, PAYLOAD, &o) };
    std::process::exit(code);
}
