# Update of version 1

Version 1 (the WinUI app, up to 1.2.5) updates itself from the GitHub release. It downloads `WirelessBatteryMonitor-<version>-win-<arch>.zip` and starts the `Wireless Battery Monitor Widget.exe` in it.

Every release therefore carries the setup in this form as well (`build-release.ps1`). Started by version 1, it installs the new program, keeps "Start with Windows", and removes version 1 once the new program runs. `installer/src/version1.rs` does this and explains the command line, which can no longer change. Settings are not taken over.

`test/test.ps1` updates a real 1.2.5 with version 1's own updater code. The *Build* workflow runs it on every pull request and for every release.

An installed MSIX of version 1 cannot update this way: it says that the release has no matching download and to install from the release page.

Leave the ZIPs out of the releases once nobody uses version 1 any more.
