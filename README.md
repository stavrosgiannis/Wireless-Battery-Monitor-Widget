<div align="center">

<img src="docs/images/logo.png" alt="" width="112" />

# Wireless Battery Monitor Widget

The battery level of your wireless mouse, headset, keyboard and controller, right on the Windows 11 taskbar.

[![Latest release](https://img.shields.io/github/v/release/stavrosgiannis/Wireless-Battery-Monitor-Widget?label=download&color=2ea44f)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/stavrosgiannis/Wireless-Battery-Monitor-Widget/build.yml?branch=master&label=build)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/actions/workflows/build.yml)
![Windows 11 · x64 · ARM64](https://img.shields.io/badge/Windows%2011-x64%20%C2%B7%20ARM64-0078D4)
[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)

<img src="docs/images/pill.png" alt="The battery pill on the Windows 11 taskbar" width="398" />

**[Download](#download)** · [Features](#features) · [Supported devices](#supported-devices) · [Build from source](#build-from-source)

</div>

## Features

- **Every device in one pill.** Icon, battery and percentage of each connected device, right on the taskbar. Hover for the device name.
- **Charging and low battery at a glance.** Green with a bolt while charging, orange and red when low. Optional Windows notifications and a gentle pulse.
- **Live.** Plugging in, unplugging and switching between cable and wireless show up within seconds.
- **Hundreds of devices.** Read with the drivers of the [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) project. *Update devices* fetches support for new ones without an app update.
- **Fits your taskbar.** Drag the pill anywhere along the taskbar, also onto other monitors, or keep it next to the tray. It only takes free space, hides for full-screen apps and stays visible while Start is open.
- **Your look.** Light or dark, framed, frameless or capsules, one row or a 2×2 grid, which parts to show, opacity, icon size, colors, connect effects and sounds.
- **Updates in one click.** Checks GitHub at start. *Install* downloads the new version, verifies its SHA-256 and replaces the app; your settings stay.
- **Light and private.** Native code (Native AOT), about 30 MB to download and around 36 MB of memory, plus a small helper program for the devices. No data is collected; the app only connects to GitHub, for the update check and when you click *Update devices*.
- **English and German**, following Windows or set by hand.

## Screenshots

<div align="center">
<table>
  <tr>
    <td align="center" valign="top"><sub><b>Devices</b></sub><br /><img src="docs/images/window-devices.png" width="260" alt="Devices tab" /></td>
    <td align="center" valign="top"><sub><b>General</b></sub><br /><img src="docs/images/window-general.png" width="260" alt="General tab" /></td>
    <td align="center" valign="top"><sub><b>Appearance</b></sub><br /><img src="docs/images/window-appearance.png" width="260" alt="Appearance tab" /></td>
  </tr>
</table>
</div>

## Download

Get the latest version from **[Releases](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)**. It runs on Windows 11 (x64, or ARM64 for Snapdragon); nothing else has to be installed.

**Portable ZIP:** download `WirelessBatteryMonitor-<version>-win-x64.zip` (or `-arm64`), extract it to a folder you keep and start `Wireless Battery Monitor Widget.exe`. If SmartScreen says "Windows protected your PC", choose *More info* → *Run anyway*.

<details>
<summary><b>MSIX</b> (installed, with a Start menu entry)</summary>

<br />

The package is self-signed. Once, install `WirelessBatteryMonitor.cer` from the release into *Local Machine* → *Trusted People*, in an administrator PowerShell:

```powershell
Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then double-click the `.msix` and choose *Install*.

</details>

Later versions are installed from the app itself. The `README.txt` in the ZIP says where the settings are kept and how to remove the app.

## Usage

- **Click** the pill to open the window; click again or press <kbd>Esc</kbd> to close it.
- **Drag** the pill to move it along the taskbar or to another monitor.
- **Right-click** the pill for *Open window*, *Refresh now*, *Start with Windows*, *Reset position*, an available update and *Quit*. There is no tray icon.
- With *Hide on hover* on, hold <kbd>Ctrl</kbd> to keep the pill under the mouse.
- The pill appears once a device reports a battery level. Until then, start the app again to open its window.

## Supported devices

The app reads devices with the drivers of **[BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor)** by ferloom. Its **[list of supported devices](https://github.com/ferloom/Wireless-Device-Battery-Monitor#supported-devices)** is the list of this app too: about 300 device families, among them

| | |
|---|---|
| **Mice and keyboards** | Logitech, Razer, SteelSeries, Corsair, ASUS ROG, HyperX, Lamzu, Pulsar, Zowie, Vaxee, Endgame Gear, Glorious, Keychron and many more |
| **Headsets** | Logitech, SteelSeries Arctis, Razer, HyperX, Corsair, Turtle Beach, ASUS ROG, Sony INZONE, Audeze, JBL, Jabra and more |
| **Controllers** | Xbox, PlayStation, 8BitDo and more |
| **Bluetooth** | Any device that reports its battery level to Windows |

To look up a device, type its name into the search under *General* → **Compatibility**.

**New devices without an app update:** *General* → *Compatibility* → **Update devices** fetches the newest device state and uses it right away. This repository's GitHub Actions look for new BatteryHub code every hour and build it by themselves, so the button is usually one to two hours behind BatteryHub at most.

That code is not reviewed here before you get it. What protects you: it is only published when it builds and answers the app in a test, the app verifies its SHA-256, and a device state that cannot read your devices gives way to the one before it. Without a click on the button, the app stays with the state it came with.

**Not read:** a few receivers have to be switched to another mode before they tell their battery level, and this app only ever asks. That leaves out the Razer BlackShark V2 Pro (2023) and the Barracuda X, Pro and 2.4 on their dongles and the Logitech G435 on its first receiver (046D:0ACB). The search says so for each of them.

### Your device is missing?

In the app, open *General* → **Compatibility** → *Create request on GitHub*. The app opens a pre-filled issue with the technical data of your devices (VID/PID, HID usages, Bluetooth class); no serial numbers, paths or names, and nothing is sent until you click *Submit* on GitHub. You can also [open a device request](../../issues/new?template=device-request.yml) by hand.

Support for new devices is written in the [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) project and arrives here with *Update devices*.

## Build from source

You need Windows 11, the [.NET 10 SDK](https://dotnet.microsoft.com/download), [Rust](https://rustup.rs) and *Desktop development with C++* of Visual Studio or its Build Tools (the MSVC linker). The *WinUI application development* workload is optional (F5 debugging).

```powershell
git clone --recurse-submodules https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget.git
cd Wireless-Battery-Monitor-Widget
./native/build.ps1   # the helper program that reads the devices; again after a pull that changes native/ or external/
dotnet run --project src -p:Platform=x64 -p:WinAppRunDevTools=off
```

In a clone made without `--recurse-submodules`, run `git submodule update --init` first. `./native/build.ps1 -BatteryHub main` takes BatteryHub's newest drivers instead of the ones this repository points to. Without the helper program the app builds and starts, but finds no devices.

`dotnet run` registers the app as a development package, so afterwards it can also be started from the Start menu (the `.exe` in `bin\` does not start on its own). `-p:WinAppRunDevTools=off` hides the developer tools button that would sit on top of the pill. In Visual Studio, open `Wireless Battery Monitor Widget.slnx`, choose `x64` and press <kbd>F5</kbd>.

```powershell
# Tests
dotnet test --project tests/WirelessBatteryMonitor.Tests.csproj

# Portable build like the release ZIP (Native AOT)
dotnet publish src -c Release -p:Platform=x64 -p:Portable=true -o out\app
```

If the Native AOT publish fails with MSB3073 because `vswhere.exe` is not found, add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH`. Releases are built by the *Release* workflow on GitHub Actions, with the version taken from the git tag.

How the code is organized, the data flow and how devices are read and updated: **[ARCHITECTURE.md](ARCHITECTURE.md)**.

## Credits

- **[BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor)** by ferloom and its contributors (GPL-3.0-or-later), a rewrite of [Wireless Device Battery Monitor](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) by krisgfx9: every device this app shows is read with its drivers. Its README names the projects and people the device protocols come from
- [WinUIEx](https://github.com/dotMorten/WinUIEx) for the transparent window backdrop

## License

[GPL-3.0](LICENSE)
