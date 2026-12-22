<div align="center">

<img src="../res/wireless-battery-monitor.png" alt="" width="112" />

# Wireless Battery Monitor

The battery level of your wireless mouse, headset, keyboard and controller, right on the Windows taskbar.

[![Latest release](https://img.shields.io/github/v/release/stavrosgiannis/Wireless-Battery-Monitor-Widget?label=download&color=2ea44f)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/stavrosgiannis/Wireless-Battery-Monitor-Widget/ci.yml?branch=master&label=build)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/actions/workflows/ci.yml)
[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue)](../LICENSE)

<img src="../res/screenshot-taskbar.png" alt="Headset 72% and mouse 71% on the Windows 11 taskbar" width="402" /><br />
<img src="../res/screenshot-card.png" alt="Hover card: 71%, about 3 d 13 h left, chart of the last 12 hours with a forecast" width="300" />

**[Download](#download)** · [Coming from version 1](#coming-from-version-1) · [Features](#features) · [Supported devices](#supported-devices) · [Build from source](#build-from-source) · [Credits](#credits)

</div>

> [!IMPORTANT]
> **This is a modified version of [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) by ferloom and its contributors**, used under the GPL-3.0 since 22 December 2026. The device support and most of the program are their work. It is not the official BatteryHub: please report problems with this version [here](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/issues), not there.

## Download

Get the setup from **[Releases](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)**, run it and click *Install*. No administrator rights are needed.

| Your PC | File |
|---|---|
| Intel or AMD (most PCs) | `WirelessBatteryMonitor-Setup-v<version>.exe` |
| Windows on ARM (Snapdragon) | `WirelessBatteryMonitor-Setup-v<version>-arm64.exe` |

The setup is not signed. If SmartScreen says "Windows protected your PC", choose *More info* → *Run anyway*. *Smart App Control* blocks unsigned programs without such a choice.

Later versions are installed from the app: right-click the widget → *Help* → *Check for updates*. Every download is checked against its SHA-256 before it runs.

## Coming from version 1

Version 2 is a different program and does not take over the settings of version 1. Version 1 announces the new version but cannot install it, so switch once by hand:

1. Quit version 1: right-click the pill → *Quit*.
2. Install version 2 with the setup. It also removes the autostart entry of a portable version 1.
3. Remove version 1: delete the folder of the portable version, or uninstall the MSIX in *Settings → Apps → Installed apps*.

The last version 1 stays available as [v1.2.5](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/tag/v1.2.5).

## Features

- **On the taskbar.** Icon and percentage of every device, next to the clock or anywhere else on the taskbar, on one or all monitors, together or each device on its own.
- **Hover for details.** Time left, connection, and a chart of the last 12 hours with a forecast.
- **Dashboard.** Seven days of battery history, charging sessions and statistics for each device.
- **Alerts.** Warning level per device, notification when full, evening charging reminder, sound.
- **Your look.** Icons beside or above the percentage, battery rings, colors by level, own icons and card backgrounds, light and dark.
- **PC sensors.** Optional CPU, GPU, RAM and network widgets, with temperatures.
- **Mouse DPI** on the hover card for Razer and Logitech.
- **Small and private.** About 1 to 1.5 MB of memory as measured by BatteryHub. No telemetry; the app only contacts GitHub, for the release list and updates.
- **23 languages**, and you can add your own.

Everything is in the right-click menu. [BatteryHub's manual](../README.md) explains each item; where it says BatteryHub, this version has its own name, folders and registry keys, and requests go to this project's issues instead of Discord.

## Supported devices

About 300 device families: Logitech, SteelSeries, Razer, Corsair, HyperX, ASUS, Sony, Audeze, Jabra, PlayStation and Xbox controllers, AirPods, many smaller mouse and keyboard brands, and any Bluetooth device that reports its battery to Windows. The [full list](../README.md#supported-devices) names each model and how it is read.

**Your device is missing?** Right-click the widget → *Help* → *Request support for a device*. The app opens a filled-in GitHub issue; nothing is sent until you submit it there. You can also [open a request](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/issues/new?template=device-request.yml) by hand.

## Build from source

You need Windows, [Rust](https://rustup.rs) 1.99 or newer (MSVC) and the Visual Studio Build Tools with the Windows SDK.

```powershell
git clone https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget.git
cd Wireless-Battery-Monitor-Widget
cargo run --release     # build and start
cargo test              # tests
```

`.\build-release.ps1` builds the setups for x64 and ARM64 into `release\`. It also needs `rustup target add aarch64-pc-windows-msvc` and the ARM64 build tools of Visual Studio. Releases are built by the *Release* workflow, with the version taken from the git tag.

What differs from BatteryHub and how a newer BatteryHub is merged: **[docs/UPSTREAM.md](../docs/UPSTREAM.md)**.

## Credits

- [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) by [ferloom](https://github.com/ferloom) and [its contributors](../README.md#contributors), the base of this program
- [The original BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) by [krisgfx9](https://github.com/krisgfx9), which it is based on in turn
- The projects whose protocol work is used are named with each device in the [device list](../README.md#supported-devices)
- [PawnIO](https://pawnio.eu) modules by namazso for the CPU temperature (LGPL-2.1-or-later, [assets/pawnio](../assets/pawnio))

## License

[GPL-3.0-or-later](../LICENSE), like BatteryHub.
