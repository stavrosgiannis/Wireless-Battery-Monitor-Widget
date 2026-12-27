// Embeds the icon, res/app.manifest (Windows 10 compatibility - required for the taskbar strip's
// layered child window - per-monitor DPI awareness, common controls 6) and version info.
#[path = "res/resources.rs"]
mod resources;

fn main() {
    // The app version comes from the release (WBM_VERSION); the VERSION file is the version of
    // BatteryHub this code is based on.
    let root = std::path::PathBuf::from(std::env::var("CARGO_MANIFEST_DIR").unwrap());
    println!("cargo:rustc-env=BH_VERSION={}", resources::app_version());
    let upstream = std::fs::read_to_string(root.join("VERSION")).unwrap().trim().to_string();
    println!("cargo:rerun-if-changed=VERSION");
    println!("cargo:rustc-env=BH_UPSTREAM_VERSION={upstream}");
    // Public half of the release-signing key (scripts/new-signing-key.ps1): when present, the
    // updater only starts setups whose SHA256SUMS.txt carries a valid signature from it.
    let key = root.join("release-signing.pub");
    println!("cargo:rerun-if-changed={}", key.display());
    if let Ok(hex) = std::fs::read_to_string(&key) {
        let hex = hex.trim();
        assert!(hex.len() == 128 && hex.chars().all(|c| c.is_ascii_hexdigit()), "release-signing.pub must hold 64 bytes (X || Y) as hex");
        println!("cargo:rustc-env=BH_RELEASE_KEY={hex}");
    }
    let dir = root.join("res");
    resources::embed_for(&dir, "Wireless Battery Monitor - battery levels of wireless devices", None, &["wireless-battery-monitor", "batteryhub-json"]);
}
