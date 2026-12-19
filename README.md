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
- **Live.** Plugging in, unplugging, switching between cable and wireless show up immediately, without busy polling.
- **Fits your taskbar.** Drag the pill anywhere along the taskbar, also onto other monitors, or keep it next to the tray. It only takes free space, hides for full-screen apps and stays visible while Start is open.
- **Your look.** Light or dark, framed, frameless or capsules, one row or a 2×2 grid, which parts to show, opacity, icon size, colors, connect effects and sounds.
- **Updates in one click.** Checks GitHub at start. *Install* downloads the new version, verifies its SHA-256 and replaces the app; your settings stay.
- **Light and private.** Native code (Native AOT), about 29 MB to download and around 36 MB of memory. No data is collected; the update check is the only connection the app makes.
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

| Vendor | Devices |
|---|---|
| **Bluetooth** | Any Bluetooth device that reports its battery level to Windows ✅ |
| **Logitech** | LIGHTSPEED, Bolt and Unifying mice and keyboards, e.g. G502 X PLUS ✅ · MX, POP and Lift devices over Bluetooth · headsets G533, G633, G635, G733, G933, G935, PRO, PRO X, PRO X 2 ✅, PRO X 3 |
| **SteelSeries** | Arctis Nova Pro Wireless, incl. the spare battery in the base ✅ · Arctis Nova Pro Omni, Nova 7 / 7X / 7P, Nova 5 / 5X, Nova 3P / 3X, Arctis 7+, GameBuds, Arctis 7 / Pro, Arctis 1 / 7X / 7P |
| **Razer** | Wireless mice: DeathAdder V2 / V3 / V4 Pro, Viper Ultimate / V2 Pro / V3 Pro / V3 HyperSpeed, Basilisk Ultimate / V3 Pro / V3 X / X HyperSpeed, Naga Pro / V2 Pro, Cobra Pro / HyperSpeed, Pro Click (V2), Orochi V2 and more |
| **Corsair** | Void / Void Pro / Void Elite / HS70 Wireless, Virtuoso SE / RGB Wireless XT · Dark Core RGB SE / Pro SE, Ironclaw RGB Wireless (SE), Harpoon RGB Wireless, M65 RGB Ultra Wireless, M75 Wireless, K70 PRO MINI Wireless |
| **HyperX** | Cloud II Wireless, Cloud Alpha 2 Wireless |
| **Sony** | INZONE H5, INZONE H9 II |
| **EPOS** | H3PRO Hybrid |
| **Audeze** | Maxwell, Maxwell 2 |
| **Jabra** | Headsets on Link 380 / Link 390, Evolve2 65 Flex, Evolve3 75 |
| **PlayStation** | DUALSHOCK 4, DualSense, DualSense Edge (USB, Bluetooth, DUALSHOCK 4 USB Wireless Adaptor); DUALSHOCK 3 with a driver |
| **Xbox** | Xbox 360 Wireless Controller; Xbox One, Series X\|S, Elite, Adaptive (Xbox Wireless Adapter or Bluetooth) |

✅ tested with this app. All other models follow documented protocols but nobody has confirmed them yet; the app marks them *Model not confirmed yet*. If yours works, or doesn't, please say so in a [device request](../../issues/new?template=device-request.yml).

<details>
<summary><b>How each vendor is read, and known limits</b></summary>

<br />

| Vendor | How |
|---|---|
| Bluetooth | Windows battery property, GATT Battery Service as fallback |
| Logitech | HID++ 2.0 through the receiver, the USB cable or Bluetooth LE (usage page FF43, as documented by [Solaar](https://github.com/pwr-Solaar/Solaar)); headsets as documented by [HeadsetControl](https://github.com/Sapd/HeadsetControl) |
| SteelSeries, HyperX, Sony, EPOS, Audeze, Jabra | Status query on the receiver, base station, dongle or cable, as documented by [HeadsetControl](https://github.com/Sapd/HeadsetControl) |
| Razer | Feature report on the HyperSpeed dongle or the cable; ids and timings from [razer-battery-report](https://github.com/xzeldon/razer-battery-report) |
| Corsair | Status query on the headset receiver; Bragi property query on the Slipstream receiver or the cable, as documented by [ckb-next](https://github.com/ckb-next/ckb-next) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) |
| PlayStation | Battery byte in the controller's own input reports, nothing is sent (layouts from hid-playstation / hid-sony and [SDL](https://github.com/libsdl-org/SDL)) |
| Xbox | XInput, part of Windows |

- **Razer:** Basilisk V4 Pro, Viper V4 Pro, the Naga V3 Pro dongle, keyboards and headsets are not read yet.
- **Corsair:** only the first device behind a Slipstream receiver is read.
- **PlayStation:** over Bluetooth, DUALSHOCK 4 and DualSense report their battery only after a program like Steam or DS4Windows has switched them to full reports. The app never switches them itself (that breaks games that use the basic report), so until then they appear without a level. A DUALSHOCK 3 needs a driver such as [DsHidMini](https://github.com/nefarius/DsHidMini) (SXS mode; in its DS4Windows mode it shows up as a DUALSHOCK 4).
- **Xbox:** XInput only knows four levels (shown as 5 / 25 / 60 / 100 %) and no charging state; a controller on its USB cable is not shown. Over Bluetooth, Series X|S controllers also report an exact level to Windows, which is shown instead.

</details>

### Your device is missing?

In the app, open *General* → **Request compatibility** → *Create request on GitHub*. The app opens a pre-filled issue with the technical data needed to add your device (VID/PID, HID usages, Bluetooth class); no serial numbers, paths or names, and nothing is sent until you click *Submit* on GitHub. If your device is listed but its level looks wrong, press **Test battery query** first: the app asks each known device once for its battery (read-only) and adds the raw answers.

You can also [open a device request](../../issues/new?template=device-request.yml) by hand.

## Build from source

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Visual Studio with the *WinUI application development* workload is optional (F5 debugging).

```powershell
git clone https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget.git
cd Wireless-Battery-Monitor-Widget
dotnet run --project src -p:Platform=x64 -p:WinAppRunDevTools=off
```

`dotnet run` registers the app as a development package, so afterwards it can also be started from the Start menu (the `.exe` in `bin\` does not start on its own). `-p:WinAppRunDevTools=off` hides the developer tools button that would sit on top of the pill. In Visual Studio, open `Wireless Battery Monitor Widget.slnx`, choose `x64` and press <kbd>F5</kbd>.

```powershell
# Tests
dotnet test --project tests/WirelessBatteryMonitor.Tests.csproj

# Portable build like the release ZIP (Native AOT)
dotnet publish src -c Release -p:Platform=x64 -p:Portable=true -o out\app
```

The Native AOT publish also needs *Desktop development with C++* (the MSVC linker; the Build Tools are enough). If it fails with MSB3073 because `vswhere.exe` is not found, add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH`. Releases are built by the *Release* workflow on GitHub Actions, with the version taken from the git tag.

How the code is organized, the data flow and how to add a provider for a new vendor: **[ARCHITECTURE.md](ARCHITECTURE.md)**.

## Credits

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0) for the headset protocols of SteelSeries, HyperX, Corsair, Logitech, Sony, EPOS, Audeze and Jabra; product ids, reply layouts and voltage curves are taken from it
- [razer-battery-report](https://github.com/xzeldon/razer-battery-report) (MIT) and [openrazer](https://github.com/openrazer/openrazer) for the Razer report layout; the Razer model list is taken from razer-battery-report
- [ckb-next](https://github.com/ckb-next/ckb-next) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) for Corsair's Bragi protocol and its product ids
- [Solaar](https://github.com/pwr-Solaar/Solaar) for HID++ over Bluetooth LE
- [SDL](https://github.com/libsdl-org/SDL) and the Linux drivers hid-playstation / hid-sony for the PlayStation controller reports
- [Linux-Arctis-Manager](https://github.com/elegos/Linux-Arctis-Manager) for the SteelSeries base station protocol
- [WinUIEx](https://github.com/dotMorten/WinUIEx) for the transparent window backdrop

## License

[GPL-3.0](LICENSE)
