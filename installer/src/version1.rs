//! Takes over from version 1, the WinUI app that Wireless Battery Monitor was before version 2, so
//! that its "Install" button updates to this program.
//!
//! The updater of version 1 (1.1.4 to 1.2.5) knows two downloads of a release. Both hold this setup
//! under the name of version 1's exe (see installer/version1):
//!  * `WirelessBatteryMonitor-<version>-win-<arch>.zip` for the portable app. It is unpacked to
//!    `.update\app` in the app's folder, its exe is started with `--apply-update --pid N --app-dir
//!    "C:\..." --exe "Name.exe"`, and version 1 quits. That exe has to do the rest. Here it installs
//!    this program, sees it running, and only then removes the files of version 1. When anything
//!    fails, version 1 is as it was and starts again with `--update-failed`, which tells the user.
//!  * `WirelessBatteryMonitor-<version>-win-<arch>.msix` for the installed package. Windows replaces
//!    version 1 with it and starts it. It installs this program and removes the package.
//!
//! The command line and the exit codes are version 1's: they cannot change any more.
use std::path::{Path, PathBuf};
use std::time::{Duration, Instant};

use batteryhub::install::{self as inst, Edition, HKCU, Log};
use windows::ApplicationModel::{StartupTask, StartupTaskState};
use windows::Management::Deployment::PackageManager;
use windows::Win32::Foundation::{CloseHandle, ERROR_SUCCESS, WAIT_OBJECT_0};
use windows::Win32::Storage::Packaging::Appx::GetCurrentPackageFullName;
use windows::Win32::System::Threading::{OpenProcess, PROCESS_SYNCHRONIZE, WaitForSingleObject};
use windows::Win32::UI::WindowsAndMessaging::FindWindowW;
use windows::core::{HSTRING, PCWSTR, PWSTR};

use crate::setup::{self, Choices, Plan};

const APPLY_UPDATE: &str = "--apply-update";
const UPDATE_FAILED: &str = "--update-failed";
/// Ours: this setup runs from the temporary files, so that the folder of version 1 can go.
const FROM_TEMP: &str = "--from-temp";
/// Ours: `--from-package <full name> yes|no`, started by the setup in the package of version 1's MSIX
/// (yes: it started with Windows).
const FROM_PACKAGE: &str = "--from-package";

// Exit codes of version 1's update helper.
const SUCCESS: i32 = 0;
const INVALID_ARGUMENTS: i32 = 2;
const APP_DID_NOT_QUIT: i32 = 3;
const NEW_VERSION_DID_NOT_START: i32 = 5;

/// Startup task of version 1's MSIX.
const STARTUP_TASK: &str = "WirelessBatteryMonitorStartup";
/// Written into the ZIPs from 1.2.4 on: the top-level files and folders of version 1, one per line.
const FILE_LIST: &str = "app-files.txt";
/// The same for the ZIPs before that (1.0.0 to 1.2.3).
const OLDER_FILES: &str = include_str!("version1-files.txt");
const WORK_DIR: &str = ".update";
const BACKUP_DIR: &str = ".update-backup";

const TIMEOUT: Duration = Duration::from_secs(60);

#[derive(Debug, PartialEq)]
struct Request {
    pid: u32,
    app_dir: PathBuf,
    /// File name of version 1's exe in `app_dir`.
    exe: String,
}

fn parse(args: &[String]) -> Option<Request> {
    if args.first()? != APPLY_UPDATE {
        return None;
    }
    let value = |name: &str| args[1..].chunks_exact(2).find(|pair| pair[0] == name).map(|pair| pair[1].clone());
    let (pid, app_dir, exe) = (value("--pid")?.parse().ok()?, PathBuf::from(value("--app-dir")?), value("--exe")?);
    // The exe is a bare file name next to the app, never a path.
    (app_dir.is_absolute() && plain_name(&exe) && exe.to_lowercase().ends_with(".exe")).then_some(Request { pid, app_dir, exe })
}

fn plain_name(name: &str) -> bool {
    !name.is_empty() && name != "." && name != ".." && !name.contains(['\\', '/', ':', '*', '?', '"', '<', '>', '|'])
}

/// Runs the update when version 1 started this setup. None: it is an ordinary start of the setup.
pub fn run(ed: &Edition, payload: &[u8], args: &[String]) -> Option<i32> {
    match args.first().map(String::as_str) {
        Some(APPLY_UPDATE) => {
            let Some(request) = parse(args) else { return Some(INVALID_ARGUMENTS) };
            if args.last().is_some_and(|a| a != FROM_TEMP) {
                let again: Vec<String> = args.iter().cloned().chain([FROM_TEMP.to_string()]).collect();
                if continue_from_temp(&again).is_ok() {
                    return Some(SUCCESS);
                }
            }
            Some(replace_portable(ed, payload, &request))
        }
        Some(FROM_PACKAGE) => replace_package(ed, payload, args.get(1)?, args.get(2).is_some_and(|a| a == "yes")),
        _ => {
            let package = current_package()?;
            let autostart = if startup_task_on().unwrap_or(false) { "yes" } else { "no" };
            continue_from_temp(&[FROM_PACKAGE.to_string(), package, autostart.to_string()]).ok().map(|()| SUCCESS)
        }
    }
}

/// Starts a copy of this setup from the temporary files: a running program cannot delete itself, and
/// one inside a package ends with the package. The copy has a fixed name, so there is only ever one.
fn continue_from_temp(args: &[String]) -> std::io::Result<()> {
    let temp = std::env::temp_dir();
    let copy = temp.join("WirelessBatteryMonitor-Setup-from-version-1.exe");
    std::fs::copy(std::env::current_exe()?, &copy)?;
    std::process::Command::new(&copy).args(args).current_dir(&temp).spawn().map(|_| ())
}

// ---- portable ZIP ------------------------------------------------------------------------------

fn replace_portable(ed: &Edition, payload: &[u8], request: &Request) -> i32 {
    let log = Log::new(&format!("{} {} - Update from version 1 (portable)", ed.name, inst::version_label()), None);
    if !wait_for_exit(request.pid) {
        log.error("Version 1 did not quit. Nothing was changed.");
        return APP_DID_NOT_QUIT;
    }
    let old_exe = request.app_dir.join(&request.exe);
    if let Err(e) = take_over(ed, payload, &log, run_value_on(), inst::file_version(&old_exe)) {
        log.error(format!("Version 1 stays: {e}"));
        if let Err(e) = std::process::Command::new(&old_exe).arg(UPDATE_FAILED).current_dir(&request.app_dir).spawn() {
            log.error(format!("Could not start {}: {e}", old_exe.display()));
        }
        return NEW_VERSION_DID_NOT_START;
    }
    remove_portable(&log, request);
    log.ok("Done");
    SUCCESS
}

/// Deletes the files and folders of version 1. Anything else in its folder is the user's and stays.
fn remove_portable(log: &Log, request: &Request) {
    let list = std::fs::read_to_string(request.app_dir.join(FILE_LIST)).ok();
    for name in names_to_remove(list.as_deref(), &request.exe) {
        let path = request.app_dir.join(&name);
        if !path.exists() {
            continue;
        }
        match remove_with_retries(&path) {
            Ok(()) => log.detail(format!("deleted {}", path.display())),
            Err(e) => log.warn(format!("Could not delete {}: {e}", path.display())),
        }
    }
    // The folder too, when nothing is left in it and it was made for the app: the ZIP may have been
    // unpacked straight into Downloads or onto the desktop.
    let name = request.app_dir.file_name().map(|n| n.to_string_lossy().to_lowercase().replace(' ', "")).unwrap_or_default();
    if name.starts_with("wirelessbatterymonitor") && std::fs::remove_dir(&request.app_dir).is_ok() {
        log.ok(format!("Removed empty folder {}", request.app_dir.display()));
    }
}

fn names_to_remove(list: Option<&str>, exe: &str) -> Vec<String> {
    let mut names: Vec<String> = list.unwrap_or(OLDER_FILES).trim_start_matches('\u{feff}').lines().map(|l| l.trim().to_string()).collect();
    names.extend([exe, FILE_LIST, BACKUP_DIR, WORK_DIR].map(String::from));
    names.retain(|n| plain_name(n));
    names
}

/// A file can stay locked for a moment after its program ended (virus scanner).
fn remove_with_retries(path: &Path) -> std::io::Result<()> {
    let mut attempt = 0;
    loop {
        match if path.is_dir() { std::fs::remove_dir_all(path) } else { std::fs::remove_file(path) } {
            Err(_) if attempt < 20 => attempt += 1,
            done => return done,
        }
        std::thread::sleep(Duration::from_millis(250));
    }
}

fn wait_for_exit(pid: u32) -> bool {
    unsafe {
        // No such process: it is already gone.
        let Ok(process) = OpenProcess(PROCESS_SYNCHRONIZE, false, pid) else { return true };
        let ended = WaitForSingleObject(process, TIMEOUT.as_millis() as u32) == WAIT_OBJECT_0;
        let _ = CloseHandle(process);
        ended
    }
}

/// "Start with Windows" of the portable version 1, also not switched off in Windows Settings (then
/// the first byte is odd).
fn run_value_on() -> bool {
    batteryhub::util::reg_get_string(inst::RUN_KEY, setup::WINUI_RUN_VALUE).is_some()
        && batteryhub::util::reg_get_binary(inst::STARTUP_APPROVED_KEY, setup::WINUI_RUN_VALUE)
            .and_then(|state| state.first().copied())
            .is_none_or(|first| first & 1 == 0)
}

// ---- MSIX --------------------------------------------------------------------------------------

fn current_package() -> Option<String> {
    let mut name = [0u16; 256];
    let mut len = name.len() as u32;
    let found = unsafe { GetCurrentPackageFullName(&mut len, Some(PWSTR(name.as_mut_ptr()))) } == ERROR_SUCCESS;
    found.then(|| batteryhub::util::from_wide(&name))
}

fn startup_task_on() -> windows::core::Result<bool> {
    let state = StartupTask::GetAsync(&HSTRING::from(STARTUP_TASK))?.join()?.State()?;
    Ok(state == StartupTaskState::Enabled || state == StartupTaskState::EnabledByPolicy)
}

/// None when it failed: then the setup opens its window, where the user can try again.
fn replace_package(ed: &Edition, payload: &[u8], package: &str, autostart: bool) -> Option<i32> {
    let log = Log::new(&format!("{} {} - Update from version 1 (MSIX)", ed.name, inst::version_label()), None);
    log.info(format!("package of version 1: {package}; this process runs in the package: {}", current_package().is_some()));
    if let Err(e) = take_over(ed, payload, &log, autostart, None) {
        log.error(e);
        return None;
    }
    // Windows may refuse, for example on a managed PC. Then it stays in Settings > Apps, and starting
    // it only does all this again.
    match remove_package(package) {
        Ok(()) => log.ok(format!("Removed the package {package}")),
        Err(e) => log.warn(format!("Could not remove the package {package}: {e}")),
    }
    log.ok("Done");
    Some(SUCCESS)
}

fn remove_package(package: &str) -> windows::core::Result<()> {
    PackageManager::new()?.RemovePackageAsync(&HSTRING::from(package))?.join()?.ExtendedErrorCode()?.ok()
}

// ---- both --------------------------------------------------------------------------------------

/// Installs this program, starts it and waits until it runs. On an error nothing of it stays.
fn take_over(ed: &Edition, payload: &[u8], log: &Log, autostart: bool, from: Option<String>) -> Result<(), String> {
    let quiet = |_: f32, _: &str| {};
    let st = setup::read_state(ed);
    let old_run_value = batteryhub::util::reg_get_string(inst::RUN_KEY, setup::WINUI_RUN_VALUE);
    log.info(format!("Version 1: {}, starts with Windows: {autostart}", from.as_deref().unwrap_or("version unknown")));

    let installed = if matches!(setup::plan(&st), Plan::Downgrade(_)) {
        log.info("A newer version is installed already. It stays.");
        setup::remove_winui_autostart(log);
        setup::launch(ed, log, &st.exe);
        Ok(st.exe.clone())
    } else {
        // The program says "Update finished: v1.2.5 -> v2.0.0" once when it starts.
        if let (Some(from), Some(k)) = (&from, inst::create(HKCU, ed.settings_key)) {
            k.set_string("UpdatedFrom", from);
        }
        let choices = Choices {
            desktop: st.installed && st.desktop,
            start_menu: true,
            autostart: autostart || (st.installed && st.autostart),
            keep_autostart: false,
            launch: true,
            notify: false,
        };
        setup::install(ed, payload, log, &st, &choices, &quiet).map(|_| if st.installed { st.exe.clone() } else { ed.default_dir().join(ed.exe) })
    };
    let error = match installed {
        Ok(exe) if runs(ed, &exe) => return Ok(()),
        Ok(_) => "the new version did not start".to_string(),
        Err(e) => e,
    };
    if !st.installed {
        let _ = setup::uninstall(ed, log, &setup::read_state(ed), false, &quiet);
    }
    if let (Some(command), Some(run)) = (old_run_value, inst::open(HKCU, inst::RUN_KEY, true)) {
        run.set_string(setup::WINUI_RUN_VALUE, &command);
    }
    Err(error)
}

/// Waits for the program's main window. A PC that is only slow keeps the new version.
fn runs(ed: &Edition, exe: &Path) -> bool {
    let class = HSTRING::from(ed.window_class);
    let start = Instant::now();
    loop {
        let running = !inst::processes_running(exe).is_empty();
        if running && unsafe { FindWindowW(&class, PCWSTR::null()) }.is_ok() {
            return true;
        }
        if !running && start.elapsed() > Duration::from_secs(5) {
            return false;
        }
        if start.elapsed() > TIMEOUT {
            return running;
        }
        std::thread::sleep(Duration::from_millis(250));
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn args(list: &[&str]) -> Vec<String> {
        list.iter().map(|a| a.to_string()).collect()
    }

    /// The command line exactly as version 1 builds it (UpdateHelper.BuildArguments).
    #[test]
    fn reads_the_command_line_of_version_1() {
        let line = ["--apply-update", "--pid", "4711", "--app-dir", r"C:\Tools\WirelessBatteryMonitor", "--exe", "Wireless Battery Monitor Widget.exe"];
        let expected = Request { pid: 4711, app_dir: r"C:\Tools\WirelessBatteryMonitor".into(), exe: "Wireless Battery Monitor Widget.exe".into() };
        assert_eq!(parse(&args(&line)), Some(expected));
        let mut from_temp = args(&line);
        from_temp.push(FROM_TEMP.into());
        assert_eq!(parse(&from_temp), parse(&args(&line)));
    }

    #[test]
    fn refuses_a_wrong_command_line() {
        let with = |pid: &str, dir: &str, exe: &str| parse(&args(&["--apply-update", "--pid", pid, "--app-dir", dir, "--exe", exe]));
        assert!(with("1", r"C:\App", "a.exe").is_some());
        assert!(with("x", r"C:\App", "a.exe").is_none());
        assert!(with("1", r"App", "a.exe").is_none());
        assert!(with("1", r"C:\App", r"..\a.exe").is_none());
        assert!(with("1", r"C:\App", "a.txt").is_none());
        assert!(parse(&args(&["--apply-update", "--pid", "1"])).is_none());
        assert!(parse(&args(&["/install"])).is_none());
        assert!(parse(&[]).is_none());
    }

    #[test]
    fn deletes_only_what_belongs_to_version_1() {
        let app = "Wireless Battery Monitor Widget.exe";
        let dir = std::env::temp_dir().join(format!("wbm-version1-{}", std::process::id())).join("WirelessBatteryMonitor-1.2.5-win-x64");
        std::fs::create_dir_all(dir.join("Assets")).unwrap();
        std::fs::create_dir_all(dir.join(r".update\app")).unwrap();
        std::fs::create_dir_all(dir.join("mine")).unwrap();
        for file in [app, "Assets\\a.png", "resources.pri", "notes.txt", ".update\\started"] {
            std::fs::write(dir.join(file), "x").unwrap();
        }
        std::fs::write(dir.join(FILE_LIST), format!("\u{feff}{app}\r\nAssets\r\nresources.pri\r\n..\r\n..\\outside\r\n\r\n{FILE_LIST}\r\n")).unwrap();
        let request = Request { pid: 0, app_dir: dir.clone(), exe: app.into() };
        let log = Log::new("test", None);
        remove_portable(&log, &request);
        let left = |dir: &Path| {
            let mut names: Vec<_> = std::fs::read_dir(dir).unwrap().map(|e| e.unwrap().file_name().into_string().unwrap()).collect();
            names.sort();
            names
        };
        assert_eq!(left(&dir), ["mine", "notes.txt"]);
        // Nothing of the user's left: the folder goes too.
        std::fs::remove_dir(dir.join("mine")).unwrap();
        std::fs::remove_file(dir.join("notes.txt")).unwrap();
        remove_portable(&log, &request);
        assert!(!dir.exists());
        std::fs::remove_dir(dir.parent().unwrap()).unwrap();
    }

    #[test]
    fn older_versions_have_a_built_in_list() {
        let names = names_to_remove(None, "a.exe");
        assert!(names.len() > 280 && names.iter().any(|n| n == "coreclr.dll") && names.iter().any(|n| n == "Assets"));
        assert_eq!(names.last().map(String::as_str), Some(WORK_DIR));
        assert!(!names_to_remove(Some("only.dll"), "a.exe").iter().any(|n| n == "coreclr.dll"));
    }
}
