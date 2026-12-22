# Update packages for version 1

Version 1 (the WinUI app, up to 1.2.5) updates itself from the GitHub release. It looks for one of these two files and installs nothing else:

| Version 1 was | It downloads | What is in it |
|---|---|---|
| the portable ZIP | `WirelessBatteryMonitor-<version>-win-<arch>.zip` | the setup, named `Wireless Battery Monitor Widget.exe` |
| the installed MSIX | `WirelessBatteryMonitor-<version>-win-<arch>.msix` | the same, with the package identity of version 1 |

Every release therefore carries the setup in these two forms as well. Started by version 1, it installs the new program, keeps "Start with Windows", and removes version 1 once the new program runs. `installer/src/version1.rs` does this and explains the command line, which can no longer change. Settings are not taken over.

- `pack.ps1` makes both files. The MSIX needs the certificate version 1 was signed with (`CN=stavrosgiannis`, the repository secrets `MSIX_CERT_PFX_BASE64` and `MSIX_CERT_PASSWORD`).
- `test/test.ps1` updates a real 1.2.5 with version 1's own updater code. The *Build* workflow runs it on every pull request and for every release.

Leave the files out of the releases once nobody uses version 1 any more.
