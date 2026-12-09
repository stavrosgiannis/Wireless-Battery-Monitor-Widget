## Download

| | x64 (most PCs) | ARM64 (Snapdragon) |
|---|---|---|
| **Portable** – entpacken und starten, keine Installation | `WirelessBatteryMonitor-<version>-win-x64.zip` | `…-win-arm64.zip` |
| **MSIX** – Installation mit Startmenü-Eintrag | `WirelessBatteryMonitor-<version>-win-x64.msix` | `…-win-arm64.msix` |

**ZIP:** entpacken, `Wireless Battery Monitor Widget.exe` starten (SmartScreen: „Weitere Informationen“ → „Trotzdem ausführen“). Braucht nichts weiter.

**MSIX:** das Paket ist selbst signiert. Einmalig `WirelessBatteryMonitor.cer` als Administrator in „Lokaler Computer“ → „Vertrauenswürdige Personen“ installieren:

```powershell
Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

danach die `.msix` doppelklicken. Details: `README.txt` im ZIP.
