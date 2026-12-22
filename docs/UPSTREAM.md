# This project and BatteryHub

Wireless Battery Monitor is built on [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) by ferloom (Rust, GPL-3.0-or-later). BatteryHub's git history is part of this repository, so a newer BatteryHub is a normal `git merge`. Changes here are kept small and in few places to keep these merges easy.

Until version 1.2.5 this repository held a WinUI app written in C#. It is still in the history (`git show v1.2.5:README.md`).

## Taking over a newer BatteryHub

```powershell
git remote add batteryhub https://github.com/ferloom/Wireless-Device-Battery-Monitor.git   # once
git switch -c batteryhub-update master
git fetch --no-tags batteryhub main
git merge batteryhub/main
cargo test
```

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
| Updates from this repository | `src/update.rs` |
| Logo | `res/wireless-battery-monitor.*`, sources in `res/logo/` |
| Setup removes the autostart entry of version 1 | `installer/src/setup.rs` (`remove_winui_autostart`) |
| README shown on GitHub, workflows | `.github/`. The `README.md` in the root is BatteryHub's manual, unchanged |

The library crate is still called `batteryhub`, and so are `batteryhub-json` and the names inside the code. That is on purpose: renaming them would touch almost every file.

## Versions

- Our version comes from the git tag of the release. The release workflow passes it to the build as `WBM_VERSION`; without it a build is 0.0.0.
- The file `VERSION` is the version of BatteryHub this program is based on. It is shown under *Help → Based on BatteryHub* and in device requests, and it changes only through a merge.
