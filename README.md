<div align="center">

<img src="res/wireless-battery-monitor.png" alt="" width="112" />

# Wireless Battery Monitor

The battery level of your wireless mouse, headset, keyboard and controller, right on the Windows taskbar.

[![Latest release](https://img.shields.io/github/v/release/stavrosgiannis/Wireless-Battery-Monitor-Widget?label=download&color=2ea44f)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/stavrosgiannis/Wireless-Battery-Monitor-Widget/ci.yml?branch=master&label=build)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/actions/workflows/ci.yml)
[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)

<img src="res/screenshot-taskbar.png" alt="Headset 72% and mouse 71% on the Windows 11 taskbar" width="402" /><br />
<img src="res/screenshot-card.png" alt="Hover card: 71%, about 3 d 13 h left, chart of the last 12 hours with a forecast" width="300" />

**[Download](#download)** · [Updates](#updates) · [Features](#features) · [Supported devices](#supported-devices) · [Build from source](#build-from-source) · [Credits](#credits)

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

## Updates

The app updates itself. It asks GitHub for a newer version each time it starts and tells you when there is one. Say *Yes* and it downloads the setup, checks its SHA-256, installs it and starts again. Your settings, battery history and *Start with Windows* stay.

- Look for one now: right-click the widget → *Help* → *Check for updates...*
- Update without being asked: *Settings* → *Install updates silently*
- No check at the start: *Settings* → *Automatically check for updates*
- Go back to an older version: *Help* → *Install another version...*

**From version 1** (1.1.4 to 1.2.5): press *Install* in version 1 as for any other update. It installs version 2, keeps *Start with Windows* and removes itself. Version 2 is a new program, so set up its look again. The MSIX of version 1 and versions before 1.1.4 cannot do this: remove them and run the setup.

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

## Usage

- **Right-click** the widget for everything: devices, *Appearance*, *Widget position*, *PC sensors*, *Notifications*, *Settings*, *Help* and *Exit*. There is no icon in the notification area.
- **Widget not visible**, for example because the taskbar is full? Start the app again from the Start menu, and the same menu opens at the mouse.
- **Hover** a device for its card, or right-click it → *Dashboard...* for its history.
- **Drag** a device along the widget to change the order. *Widget position* moves the widget.
- A **green bolt** means charging, a **blue bolt** full, a **red percentage** low. A **dimmed** device is asleep and shows its last level.

[BatteryHub's manual](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/README.md#using-it) explains every menu item. The menus are the same, except that there are no notification-area icons; the name, the folders and the page for device requests differ too.

## Supported devices

About 300 device families, for example:

| | |
|---|---|
| **Bluetooth** | Any device whose battery Windows shows · AirPods and Beats · Galaxy Buds, Sony, Soundcore, Nothing, OnePlus |
| **Logitech** | LIGHTSPEED, Bolt and Unifying mice and keyboards · G and PRO X headsets · ASTRO A20, A50 |
| **SteelSeries** | Arctis 1, 7, 9, Pro · Arctis Nova 3 to Pro and Elite, with the spare battery in the base · GameBuds · Aerox, Prime, Rival |
| **Razer** | Mice and keyboards · BlackShark, Barracuda, Kraken, Nari headsets |
| **Corsair, HyperX, ASUS ROG, Sony, Audeze, Jabra, JBL, Turtle Beach** | Headsets, and where they make them mice and keyboards |
| **Pulsar, LAMZU, ATK, VXE, VGN, MCHOSE, AJAZZ, AULA, Rapoo, Keychron, Glorious, Endgame Gear, ZOWIE** | Mice and keyboards |
| **Controllers** | Xbox · DualShock 4, DualSense · 8BitDo, GameSir, Flydigi |

The [full list](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/README.md#supported-devices) names each model, how it is read, and which ones nobody has confirmed yet.

**Your device is missing?** Right-click the widget → *Help* → *Request support for a device*. The app opens a filled-in GitHub issue; nothing is sent until you submit it there. You can also [open a request](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/issues/new?template=device-request.yml) by hand.

## Build from source

You need Windows, [Rust](https://rustup.rs) 1.99 or newer (MSVC) and the Visual Studio Build Tools with the Windows SDK.

```powershell
git clone https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget.git
cd Wireless-Battery-Monitor-Widget
cargo run --release     # build and start
cargo test              # tests
```

`.\build-release.ps1` builds the setups for x64 and ARM64 into `release\`. It also needs `rustup target add aarch64-pc-windows-msvc` and the ARM64 build tools of Visual Studio.

The version comes only from the git tag: *Actions → Release → Run workflow* raises the last tag by one patch (or minor, major, or an exact version), tests, builds and publishes.

What differs from BatteryHub and how a newer BatteryHub is merged: **[docs/UPSTREAM.md](docs/UPSTREAM.md)**.

## Credits

- [BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) by [ferloom](https://github.com/ferloom) and [its contributors](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/README.md#contributors), the base of this program
- [The original BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) by [krisgfx9](https://github.com/krisgfx9), which it is based on in turn
- The projects whose protocol work is used are named with each device in the [device list](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/README.md#supported-devices)
- [PawnIO](https://pawnio.eu) modules by namazso for the CPU temperature (LGPL-2.1-or-later, [assets/pawnio](assets/pawnio))

## License

[GPL-3.0-or-later](LICENSE), like BatteryHub.
