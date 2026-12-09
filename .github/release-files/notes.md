## English

Requires Windows 11, x64 or ARM64.

| | x64 (most PCs) | ARM64 (Snapdragon) |
|---|---|---|
| **Portable**: extract and run, nothing to install | `WirelessBatteryMonitor-<version>-win-x64.zip` | `…-win-arm64.zip` |
| **MSIX**: installed, with a Start menu entry | `WirelessBatteryMonitor-<version>-win-x64.msix` | `…-win-arm64.msix` |

**ZIP:** extract it to a permanent folder and start `Wireless Battery Monitor Widget.exe`. If SmartScreen says "Windows protected your PC", choose "More info" → "Run anyway". Nothing else is needed. Settings are stored in `%LOCALAPPDATA%\WirelessBatteryMonitor\settings.json`.

**MSIX:** the package is self-signed. Once, install `WirelessBatteryMonitor.cer` as administrator into "Local Machine" → "Trusted People":

```powershell
Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then double-click the `.msix`. Details: `README.txt` in the ZIP.

## Deutsch

Benötigt Windows 11, x64 oder ARM64.

| | x64 (die meisten PCs) | ARM64 (Snapdragon) |
|---|---|---|
| **Portable**: entpacken und starten, keine Installation | `WirelessBatteryMonitor-<version>-win-x64.zip` | `…-win-arm64.zip` |
| **MSIX**: Installation mit Startmenü-Eintrag | `WirelessBatteryMonitor-<version>-win-x64.msix` | `…-win-arm64.msix` |

**ZIP:** in einen dauerhaften Ordner entpacken und `Wireless Battery Monitor Widget.exe` starten. Meldet SmartScreen „Der Computer wurde durch Windows geschützt“: „Weitere Informationen“ → „Trotzdem ausführen“. Sonst ist nichts nötig. Die Einstellungen liegen in `%LOCALAPPDATA%\WirelessBatteryMonitor\settings.json`.

**MSIX:** das Paket ist selbst signiert. Einmalig `WirelessBatteryMonitor.cer` als Administrator in „Lokaler Computer“ → „Vertrauenswürdige Personen“ installieren:

```powershell
Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Danach die `.msix` doppelklicken. Details: `README.txt` im ZIP.
