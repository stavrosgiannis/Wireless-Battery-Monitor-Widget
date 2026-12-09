Wireless Battery Monitor
========================

Shows the battery level of wireless mice and headsets (Bluetooth, Logitech LIGHTSPEED,
SteelSeries) as a small widget on the Windows 11 taskbar.

DEUTSCH
-------
Portable (ZIP) – keine Installation nötig:
  1. ZIP in einen dauerhaften Ordner entpacken, z. B. %LOCALAPPDATA%\Programs\WirelessBatteryMonitor
     (nicht im Download-Ordner lassen, wenn "Mit Windows starten" genutzt wird).
  2. "Wireless Battery Monitor Widget.exe" starten. Meldet Windows SmartScreen
     "Der Computer wurde durch Windows geschützt": "Weitere Informationen" → "Trotzdem ausführen".
  3. Das Widget erscheint in der Taskleiste, das Symbol im Infobereich. Ein Klick öffnet das Fenster.
  Einstellungen: %LOCALAPPDATA%\WirelessBatteryMonitor\settings.json
  "Mit Windows starten": Eintrag unter HKCU\Software\Microsoft\Windows\CurrentVersion\Run
  Entfernen: "Mit Windows starten" ausschalten, App beenden, Ordner und
  %LOCALAPPDATA%\WirelessBatteryMonitor löschen.
  Nach dem Verschieben des Ordners die App einmal von dort starten (der Autostart-Eintrag folgt).

MSIX (Installation mit Startmenü-Eintrag):
  Das Paket ist mit einem eigenen (selbst signierten) Zertifikat signiert. Einmalig:
  1. WirelessBatteryMonitor.cer doppelklicken → "Zertifikat installieren" → "Lokaler Computer"
     → "Alle Zertifikate in folgendem Speicher speichern" → "Vertrauenswürdige Personen".
     Oder in einer Administrator-PowerShell:
       Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
  2. Die .msix für die eigene Architektur (x64 oder arm64) doppelklicken → "Installieren".
  Updates: neue .msix einfach erneut installieren, die Einstellungen bleiben.

ENGLISH
-------
Portable (ZIP), nothing to install:
  1. Extract the ZIP to a permanent folder, e.g. %LOCALAPPDATA%\Programs\WirelessBatteryMonitor.
  2. Start "Wireless Battery Monitor Widget.exe". If SmartScreen says "Windows protected your PC":
     "More info" → "Run anyway".
  Settings: %LOCALAPPDATA%\WirelessBatteryMonitor\settings.json. To remove: turn off
  "Start with Windows", quit the app, delete the folder and %LOCALAPPDATA%\WirelessBatteryMonitor.

MSIX (installed, with a Start menu entry):
  Signed with a self-signed certificate. Once: install WirelessBatteryMonitor.cer into
  "Local Machine" → "Trusted People" (admin), e.g.
    Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
  Then double-click the .msix for your architecture (x64 or arm64).

License: GPL-3.0 (see LICENSE). Source and issues:
https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget
