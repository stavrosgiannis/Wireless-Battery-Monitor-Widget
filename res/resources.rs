// Shared by build.rs and installer/build.rs: writes a .rc file with the app icon, the
// application manifest and version information, and links it into every binary of the package.
// Paths are made absolute here, so rc.exe finds the files from any directory.
// `original_name` is the file name of a package with one program (None: the package has several).

/// The version of this build: WBM_VERSION, which the release workflow sets from the git tag. Builds
/// without it are 0.0.0, older than every release, so they offer the latest release as an update.
pub fn app_version() -> String {
    println!("cargo:rerun-if-env-changed=WBM_VERSION");
    std::env::var("WBM_VERSION").ok().map(|v| v.trim().to_string()).filter(|v| !v.is_empty()).unwrap_or_else(|| "0.0.0".into())
}

#[allow(dead_code)]
pub fn embed(res_dir: &std::path::Path, description: &str, original_name: Option<&str>) {
    embed_for(res_dir, description, original_name, &[]);
}

/// The same for the binaries `bins` only (all of the package when empty).
#[allow(dead_code)]
pub fn embed_for(res_dir: &std::path::Path, description: &str, original_name: Option<&str>, bins: &[&str]) {
    let out = std::path::PathBuf::from(std::env::var("OUT_DIR").unwrap());
    let ico = res_dir.join("wireless-battery-monitor.ico");
    let manifest = res_dir.join("app.manifest");
    println!("cargo:rerun-if-changed={}", ico.display());
    println!("cargo:rerun-if-changed={}", manifest.display());

    let version = app_version();
    let mut nums: Vec<String> = version.split('.').map(str::to_string).collect();
    nums.resize(4, "0".into());
    let comma = nums.join(",");
    let esc = |p: &std::path::Path| p.display().to_string().replace('\\', "\\\\");
    let names = original_name
        .map(|n| format!("\n      VALUE \"InternalName\", \"{}\"\n      VALUE \"OriginalFilename\", \"{n}\"", n.trim_end_matches(".exe")))
        .unwrap_or_default();
    let rc = format!(
        r#"#pragma code_page(65001)
1 ICON "{ico}"
1 24 "{manifest}"
1 VERSIONINFO
FILEVERSION {comma}
PRODUCTVERSION {comma}
FILEOS 0x40004
FILETYPE 0x1
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904B0"
    BEGIN
      VALUE "CompanyName", "stavrosgiannis"
      VALUE "FileDescription", "{description}"
      VALUE "FileVersion", "{version}"{names}
      VALUE "ProductName", "Wireless Battery Monitor"
      VALUE "ProductVersion", "{version}"
      VALUE "LegalCopyright", "GPL-3.0-or-later, based on BatteryHub by ferloom"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x409, 1200
  END
END
"#,
        ico = esc(&ico),
        manifest = esc(&manifest),
    );
    let rc_path = out.join(format!("batteryhub{}.rc", bins.first().copied().unwrap_or("")));
    std::fs::write(&rc_path, rc).unwrap();
    if bins.is_empty() {
        embed_resource::compile(&rc_path, embed_resource::NONE).manifest_required().unwrap();
    } else {
        embed_resource::compile_for(&rc_path, bins, embed_resource::NONE).manifest_required().unwrap();
    }
}
