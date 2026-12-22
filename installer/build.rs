// Checks the embedded program files are there and adds the icon / manifest / version info.
#[path = "../res/resources.rs"]
mod resources;
#[path = "../res/file_version.rs"]
mod file_version;

fn main() {
    println!("cargo:rerun-if-env-changed=BH_PAYLOAD_DIR");
    let dir = std::env::var("BH_PAYLOAD_DIR").expect("set BH_PAYLOAD_DIR to the folder with wireless-battery-monitor.exe");
    let p = std::path::Path::new(&dir).join("wireless-battery-monitor.exe");
    assert!(p.exists(), "missing payload file {}", p.display());
    println!("cargo:rerun-if-changed={}", p.display());
    let manifest_dir = std::path::PathBuf::from(std::env::var_os("CARGO_MANIFEST_DIR").unwrap());
    let root = manifest_dir.parent().unwrap();
    let version = resources::app_version();
    let parts: Vec<u16> = version.split('.').map(|part| part.parse().expect("invalid WBM_VERSION component")).collect();
    assert!((2..=4).contains(&parts.len()), "WBM_VERSION must have two to four parts");
    let mut expected = [0; 4];
    expected[..parts.len()].copy_from_slice(&parts);
    let actual = file_version::product_version(&p).unwrap_or_else(|| panic!("missing product version in {}", p.display()));
    assert_eq!(actual, expected, "payload version does not match WBM_VERSION for {}", p.display());
    let res = root.join("res");
    resources::embed(&res, "Wireless Battery Monitor Setup", Some("WirelessBatteryMonitor-Setup.exe"));
    // Release builds carry a valid PE checksum (the linker leaves it at 0 otherwise).
    println!("cargo:rustc-link-arg-bins=/RELEASE");
}
