# This project and BatteryHub

Wireless Battery Monitor is built on [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) by ferloom (Rust, GPL-3.0-or-later). BatteryHub's git history is part of this repository, so a newer BatteryHub is a normal `git merge`. Changes here are kept small and in few places to keep these merges easy.

Until version 1.2.5 this repository held a WinUI app written in C#. It is still in the history (`git show v1.2.5:README.md`).

## Taking over a newer BatteryHub

```powershell
# Once per clone:
git remote add batteryhub https://github.com/ferloom/Wireless-Device-Battery-Monitor.git
git config merge.ours.driver true     # keeps our README.md (.gitattributes)

# For each new version:
git switch -c batteryhub-update master
git fetch --no-tags batteryhub main
git merge batteryhub/main
cargo test
```

Set the commit in the links to BatteryHub's manual in `README.md` to the merged one, so that its device list fits this version.

Then open a pull request and merge it with **Create a merge commit**. Squash or rebase would lose the common history, and the next merge would show every line as a conflict.

- **Never push BatteryHub's tags** here (`--no-tags` above): each `v*` tag starts our release workflow.
- Files that exist only in BatteryHub's repository were deleted here: `winget/`, `.github/FUNDING.yml`, `.github/workflows/close-confirmed.yml`, `scripts/discord_requests.py`. If they conflict, delete them again (`git rm`).
- The tests in `src/brand.rs` fail when BatteryHub changed a text that has its own version here, or added one that mentions Discord. Adapt the table there.

## What differs here

| | Where |
|---|---|
| Name, credit to BatteryHub, requests to GitHub instead of Discord | `src/brand.rs`. The sources and `lang/*.txt` keep BatteryHub's texts; `i18n::tr` passes each one through `brand::text` |
| Own folders, registry keys, autostart entry, setup name | `src/install.rs`, `src/cpuhelper.rs` (names of the CPU temperature helper) |
| Own window classes and mutex, so that both programs can run side by side | `src/bin/taskbar.rs` and the modules with windows |
| No notification-area icons; starting the program again opens its menu instead | `TRAY_ICONS` in `src/brand.rs`, asked for in `src/bin/taskbar.rs`; `open_running_menu` there |
| Updates from this repository; the check at every start is on unless switched off | `src/update.rs`, `auto_update` in `src/bin/taskbar.rs` |
| Version 1 (the WinUI app) updates itself to this program | `installer/src/version1.rs`, `installer/version1/` |
| Null checks and a parameter name that CodeQL understands (its alerts were false) | `res/file_version.rs`, `src/gui.rs`, `src/sysmon.rs`, `src/drivers/xbox_headset.rs`, `rnd` in `src/dashboard.rs` |
| Logo | `res/wireless-battery-monitor.*`, sources in `res/logo/` |
| README, workflows, release files | `README.md`, `.github/`, `build-release.ps1`. `RELEASE_NOTES.md` is BatteryHub's, unchanged |

The library crate is still called `batteryhub`, and so are `batteryhub-json` and the names inside the code. That is on purpose: renaming them would touch almost every file.

## Versions

- Our version comes only from the git tag of the release. *Actions → Release → Run workflow* raises the last tag by one patch, or by *bump* minor or major, or takes an exact version. It passes the version to the build as `WBM_VERSION`.
- Test builds of the *Build* workflow are `1.99.<run>`, local builds `0.0.0`. Both are older than every release from 2.0 on, so they offer the latest release as an update.
- The file `VERSION` is the version of BatteryHub this program is based on. It is shown under *Help → Based on BatteryHub* and in device requests, and it changes only through a merge.
