<div align="center">

<img src="docs/images/logo.png" alt="Logo" width="128" />

# Wireless Battery Monitor Widget

**The battery level of your wireless mouse, headset, keyboard and controller, right on the Windows 11 taskbar.**

[![Latest release](https://img.shields.io/github/v/release/stavrosgiannis/Wireless-Battery-Monitor-Widget?style=for-the-badge&label=Download&color=2ea44f)](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)
![Windows 11](https://img.shields.io/badge/Windows%2011-0078D4?style=for-the-badge&logo=windows11&logoColor=white)
![.NET 10](https://img.shields.io/badge/.NET%2010-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![WinUI 3](https://img.shields.io/badge/WinUI%203-0063B1?style=for-the-badge&logo=windows&logoColor=white)
![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=csharp&logoColor=white)
[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-blue?style=for-the-badge)](LICENSE)

<img src="docs/images/pill.png" alt="Battery pill on the Windows 11 taskbar" width="398" />

[Features](#features) · [Screenshots](#screenshots) · [Download](#download) · [Usage](#usage) · [Supported devices](#supported-devices) · [Request a device](#request-a-device) · [Build](#build) · [Architecture](#architecture)

</div>

---

<a id="features"></a>

## ✨ Features

| Feature | What it does |
|---|---|
| 🔋 **Taskbar pill** | A compact pill on the taskbar shows every connected device with its icon, a battery icon and the percentage. Hover for the device name. |
| ⚡ **Charging state** | A green battery with a bolt inside while a device charges. Orange and red when the battery runs low. |
| 🔄 **Live updates** | Event-driven: plugging in, unplugging, switching between cable and wireless, battery and charging changes show up immediately. No busy polling. |
| 🖱️ **Drag it anywhere** | Drag the pill along the taskbar, also onto the taskbars of other monitors, or keep it fixed next to the tray. It only goes into free gaps and moves aside when new app buttons need room. |
| 🎮 **Stays out of the way** | Hides while a full-screen app or game runs, stays visible while Start or Search is open, and can step aside while the mouse is over it (*Hide on hover*). |
| 🪟 **App window** | Click the pill for a small window with the tabs *Devices*, *General* and *Appearance*. Right-click it for a short menu. There is no tray icon. |
| 🔔 **Notifications** | Windows notifications for low battery, connect / disconnect and "fully charged". The pill can pulse while a battery is low. |
| 🎨 **Appearance** | Light / dark / system theme, framed, frameless or capsule style, which parts to show (device icon, battery, percent), one row or a 2×2 grid, horizontal or vertical battery, background opacity, icon size, connect effects and sounds, your own battery colors. |
| 🌍 **German & English** | Follows the Windows language or can be set manually. |
| ⬆️ **Updates** | Asks GitHub at start whether a new release exists. One click on *Install* (in the notification, the pill's right-click menu or *General → System*) downloads it, checks it against GitHub's SHA-256 and replaces the app; your settings stay. Nothing is installed without that click; the check can be turned off under *General → System*. |
| 🪶 **Lightweight** | Compiled to native code (Native AOT): about 29 MB to download, around 36 MB of memory and next to no CPU while idle. Its recurring work pauses while the screen is locked or off. |
| 🔒 **Private** | Collects no data. Updates are the only connections the app makes: one request to the GitHub API at start, and the download when you click *Install*. Nothing is sent along. |

<a id="screenshots"></a>

## 📸 Screenshots

<div align="center">

| Devices | General | Appearance |
|:---:|:---:|:---:|
| <img src="docs/images/window-devices.png" width="260" alt="Devices tab" /> | <img src="docs/images/window-general.png" width="260" alt="General tab" /> | <img src="docs/images/window-appearance.png" width="260" alt="Appearance tab" /> |

</div>

<a id="download"></a>

## ⬇️ Download & install

Get the latest version from **[Releases](https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest)**. It needs Windows 11 on x64 or ARM64; nothing else (.NET or the Windows App SDK) has to be installed.

| | x64 (most PCs) | ARM64 (Snapdragon) |
|---|---|---|
| **Portable**: extract and run, nothing to install | `WirelessBatteryMonitor-<version>-win-x64.zip` | `…-win-arm64.zip` |
| **MSIX**: installed, with a Start menu entry | `WirelessBatteryMonitor-<version>-win-x64.msix` | `…-win-arm64.msix` |

**Portable (ZIP):** extract it to a permanent folder (not *Downloads*, if you want *Start with Windows*) and start `Wireless Battery Monitor Widget.exe`. If SmartScreen says "Windows protected your PC", choose *More info* → *Run anyway*. Settings are stored in `%LOCALAPPDATA%\WirelessBatteryMonitor\settings.json`.

**MSIX:** the package is self-signed. Once, install `WirelessBatteryMonitor.cer` from the release into *Local Machine* → *Trusted People*, in an administrator PowerShell:

```powershell
Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then double-click the `.msix` and choose *Install*.

Later versions come through the app itself (see *Updates* above). The `README.txt` in the ZIP has the details, including how to remove the app.

<a id="usage"></a>

## 🧭 Usage

- **Click** the pill to open the app window, click again or press <kbd>Esc</kbd> to close it.
- **Drag** the pill with the left mouse button to move it along the taskbar or to another monitor.
- **Right-click** the pill for *Open window*, *Refresh now*, *Start with Windows*, *Reset position*, the update (when there is one) and *Quit*.
- With *Hide on hover* on, hold <kbd>Ctrl</kbd> to keep the pill under the mouse so you can click or right-click it.
- The pill only appears once a device reports a battery level. Until then (or while it is hidden), start the app again from the Start menu or its `.exe` to open its window; the window has a *Quit* button in its header.

<a id="supported-devices"></a>

## 🎧 Supported devices

| Source | How | Devices |
|---|---|---|
| **Bluetooth** | Windows battery property, GATT Battery Service as fallback | Every Bluetooth device that reports its battery level to Windows |
| **Logitech** | HID++ 2.0 via the receiver, the USB cable or Bluetooth LE | LIGHTSPEED, Bolt and Unifying devices, e.g. G502 X PLUS; MX / POP / Lift devices paired directly over Bluetooth ³; G headsets G533, G633, G635, G733, G933, G935, PRO X / PRO X 2 ¹ |
| **SteelSeries** | Status query on the receiver or base station | Arctis Nova Pro Wireless (incl. the spare battery in the base); Arctis Nova Pro Omni, Nova 7 / 7X / 7P, Nova 5 / 5X, Nova 3P / 3X, Arctis 7+, GameBuds, Arctis 7 / Pro, Arctis 1 / 7X / 7P ¹ |
| **HyperX** | Status query on the receiver | Cloud II Wireless, Cloud Alpha 2 Wireless ¹ |
| **Corsair** | Status query on the receiver; Bragi property query on the Slipstream receiver or the cable | Void / Void Pro / Void Elite / HS70 Wireless ¹; Virtuoso SE / Virtuoso RGB Wireless XT ¹; Dark Core RGB SE / Pro SE, Ironclaw RGB Wireless (SE), Harpoon RGB Wireless, M65 RGB Ultra Wireless, M75 Wireless, K70 PRO MINI Wireless ⁴ |
| **Razer** | Feature report query on the HyperSpeed dongle or the cable | Wireless mice: DeathAdder V2 / V3 / V4 Pro, Viper Ultimate / V2 Pro / V3 Pro / V3 HyperSpeed, Basilisk Ultimate / V3 Pro / V3 X / X HyperSpeed, Naga Pro / V2 Pro, Cobra Pro / HyperSpeed, Pro Click (V2), Orochi V2 and more ² |
| **Sony** | Vendor HCI query on the INZONE receiver | INZONE H5, INZONE H9 II ¹ |
| **EPOS** | Status query on the dongle or the cable | H3PRO Hybrid ¹ |
| **Audeze** | Status query on the dongle (polled reply) | Maxwell, Maxwell 2 ¹ |
| **Jabra** | GN protocol query on the Link dongle or the cable | Headsets on Link 380 / Link 390, Evolve2 65 Flex, Evolve3 75 ¹ |
| **PlayStation** | Battery byte in the controller's own input reports (nothing is sent) | DUALSHOCK 4, DualSense, DualSense Edge over USB, the DUALSHOCK 4 USB Wireless Adaptor or Bluetooth; DUALSHOCK 3 with a driver ⁵ |
| **Xbox** | XInput (part of Windows) | Xbox 360 Wireless Controller on the Xbox 360 receiver; Xbox One, Series X\|S, Elite, Adaptive on the Xbox Wireless Adapter or Bluetooth ⁶ |

¹ Protocols as documented by [HeadsetControl](https://github.com/Sapd/HeadsetControl); not yet confirmed with this app. If yours works (or doesn't), please say so in a [device request](../../issues/new?template=device-request.yml).

² Product ids and reply timings from [razer-battery-report](https://github.com/xzeldon/razer-battery-report) (which lists every battery mouse of openrazer); not yet confirmed with this app. Basilisk V4 Pro, Viper V4 Pro and the Naga V3 Pro dongle, Razer keyboards and headsets are not read yet.

³ Through the HID++ collection that Logitech devices offer over Bluetooth LE (usage page FF43, as documented by [Solaar](https://github.com/pwr-Solaar/Solaar)); not yet confirmed with this app.

⁴ Bragi layout as documented by [ckb-next](https://github.com/ckb-next/ckb-next) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB); not yet confirmed with this app. Only the first device behind a Slipstream receiver is read.

⁵ Report layouts from the Linux drivers hid-playstation / hid-sony and [SDL](https://github.com/libsdl-org/SDL); not yet confirmed with this app. Over Bluetooth, DUALSHOCK 4 and DualSense only report their battery once a program like Steam or DS4Windows has switched them to their full reports; the app never switches them itself (that breaks games that use the basic report), so until then they appear without a level. Windows starts a DUALSHOCK 3 only with a driver such as [DsHidMini](https://github.com/nefarius/DsHidMini) (SXS mode; in its DS4Windows mode it shows up as a DUALSHOCK 4).

⁶ Not yet confirmed with this app. XInput only knows four levels (empty, low, medium, full, shown as 5 / 25 / 60 / 100 %) and no charging state; a controller on its USB cable reports "wired" and is not shown. Over Bluetooth, Series X|S controllers also report an exact level to Windows, which the Bluetooth provider shows instead (both are merged by name).

In the app, devices of a model nobody has confirmed yet say *Model not confirmed yet* on their card. New vendors are added as self-contained providers, see [How to add a provider](ARCHITECTURE.md#how-to-add-a-new-provider).

<a id="request-a-device"></a>

## 🙋 Your device is missing?

Open the app window → *General* → **Request compatibility** → *Create request on GitHub*. The app opens a pre-filled issue with the technical data needed to add your device (VID/PID, HID usages, Bluetooth class). No serial numbers, paths or names are included, and nothing is sent without you clicking *Submit* on GitHub. If your device is listed but its level looks wrong, press **Test battery query** in the report first: the app then asks each known device once for its battery (read-only) and adds the raw answers to the report.

You can also [open a device request](../../issues/new?template=device-request.yml) by hand.

<a id="build"></a>

## 🛠️ Build & run

**Requirements**

- Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Visual Studio with the *WinUI application development* workload (optional, for F5 debugging)
- For a Release publish (Native AOT) also *Desktop development with C++* (the MSVC linker; Build Tools are enough). If `dotnet publish` fails with MSB3073 because `vswhere.exe` is not found, add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH`.

**Run from the command line**

```powershell
git clone https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget.git
cd Wireless-Battery-Monitor-Widget
dotnet run --project src -p:Platform=x64 -p:WinAppRunDevTools=off
```

`dotnet run` builds the packaged (MSIX) app and registers it with a development identity, after which it can also be started from the Start menu. Starting the `.exe` from `bin\` directly does not work, because this build needs its package identity.

> [!TIP]
> `-p:WinAppRunDevTools=off` hides the developer tools button that would otherwise sit on top of the pill.

**Visual Studio:** open `Wireless Battery Monitor Widget.slnx`, choose `x64` and press <kbd>F5</kbd>.

**Portable build** (like the release ZIP: unpackaged, self-contained, Native AOT)

```powershell
dotnet publish src -c Release -p:Platform=x64 -p:Portable=true -o out\app
```

**Tests**

```powershell
dotnet test --project tests/WirelessBatteryMonitor.Tests.csproj
```

Releases are built by the *Release* workflow on GitHub Actions; the version comes from the git tag.

<a id="architecture"></a>

## 🏗️ Architecture

```
src/             the WinUI app (project, manifest, assets, strings)
  Composition/     the only place that registers concrete providers (DI)
  UI/              taskbar pill, app window, views, controls
  Interop/         Win32: taskbars, UI Automation, context menu, theme
  Services/        notifications, language, single instance, update workflow
  Library/         class library with everything that needs no WinUI (unit-tested):
    Core/            model + provider contract (no UI, no vendor code)
    Catalog/         every supported vendor and device family, declared once
    Providers/       one folder per source: Bluetooth/, Logitech/, SteelSeries/, Razer/, Xbox/, …;
                     HidProtocols/ – shared table-driven HID reader (device table + protocol per vendor)
    Infrastructure/  shared HID transport, device watchers, input listeners
    Services/        settings, autostart, diagnostics, alert rules, update check / install
    UI/              the pill's logic without WinUI (free gaps, timers, menu, owner)
tests/           unit tests and recorded device fixtures
docs/            README images
```

Providers deliver devices, `BatteryMonitor` merges them, and the UI only ever sees the merged list. Details, data flow and the per-provider event table are in **[ARCHITECTURE.md](ARCHITECTURE.md)**.

<a id="credits"></a>

## 🙏 Credits

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0) for documenting the headset protocols of SteelSeries, HyperX, Corsair, Logitech, Sony, EPOS, Audeze and Jabra; product ids, reply layouts and voltage curves are taken from it
- [razer-battery-report](https://github.com/xzeldon/razer-battery-report) (MIT) and [openrazer](https://github.com/openrazer/openrazer) for documenting the Razer report layout; the Razer model list is taken from razer-battery-report
- [ckb-next](https://github.com/ckb-next/ckb-next) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) for documenting Corsair's Bragi protocol and its product ids
- [Solaar](https://github.com/pwr-Solaar/Solaar) for documenting HID++ over Bluetooth LE
- [SDL](https://github.com/libsdl-org/SDL) and the Linux drivers hid-playstation / hid-sony for documenting the PlayStation controller reports
- [Linux-Arctis-Manager](https://github.com/elegos/Linux-Arctis-Manager) for documenting the SteelSeries base station protocol
- [WinUIEx](https://github.com/dotMorten/WinUIEx) for the transparent window backdrop

<a id="license"></a>

## 📄 License

This project is licensed under the GNU General Public License v3.0. See [LICENSE](LICENSE) for the full text.
