//! Writes what the program says about itself: the BatteryHub commit it was built from, the version made
//! from that commit's time, and the supported device families from BatteryHub's README.
use std::path::Path;
use std::process::Command;

#[path = "src/families.rs"]
mod families;
#[path = "src/skipped.rs"]
mod skipped;
#[path = "src/version.rs"]
mod version;

fn main() {
    let hub = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../external/BatteryHub");
    let readme = hub.join("README.md");
    println!("cargo:rerun-if-changed={}", readme.display());
    println!("cargo:rerun-if-changed=src/families.rs");
    println!("cargo:rerun-if-changed=src/skipped.rs");
    println!("cargo:rerun-if-changed=src/version.rs");
    let text = std::fs::read_to_string(&readme)
        .expect("external/BatteryHub is empty: run \"git submodule update --init\" first");
    let families = families::parse(&text);
    // The app's search has nothing else to look through, so a changed README must fail the build.
    assert!(families.len() > 100, "only {} supported families found in BatteryHub's README", families.len());
    let out = Path::new(&std::env::var("OUT_DIR").unwrap()).join("families.json");
    std::fs::write(out, serde_json::to_string(&families).unwrap()).unwrap();

    let head = git(&hub, &["rev-parse", "--absolute-git-dir"]);
    println!("cargo:rerun-if-changed={head}/HEAD");
    let commit = git(&hub, &["show", "-s", "--format=%H", "HEAD"]);
    let time: i64 = git(&hub, &["show", "-s", "--format=%ct", "HEAD"]).parse().unwrap();
    println!("cargo:rustc-env=DEVICES_COMMIT={commit}");
    println!("cargo:rustc-env=DEVICES_VERSION={}", version::from_unix(time));
}

fn git(repository: &Path, args: &[&str]) -> String {
    let output =
        Command::new("git").arg("-C").arg(repository).args(args).output().expect("git is needed for the build");
    assert!(output.status.success(), "git {args:?}: {}", String::from_utf8_lossy(&output.stderr));
    String::from_utf8(output.stdout).unwrap().trim().to_string()
}
