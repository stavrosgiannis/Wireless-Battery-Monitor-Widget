Wireless Battery Monitor
========================

Shows the battery level of wireless mice, headsets, keyboards and controllers (Logitech, Razer,
SteelSeries, Corsair, HyperX, Bluetooth and many more) as a small widget on the Windows 11 taskbar.

ENGLISH
-------
Requirements: Windows 11, x64 or ARM64.

Portable (ZIP), nothing to install:
  1. Extract the ZIP to a permanent folder, e.g. %LOCALAPPDATA%\Programs\WirelessBatteryMonitor
     (do not leave it in the Downloads folder if you use "Start with Windows").
  2. Start "Wireless Battery Monitor Widget.exe". If Windows SmartScreen says
     "Windows protected your PC": "More info" → "Run anyway".
  3. The widget appears on the taskbar once a device reports its battery level. A click opens the
     window, a right-click a short menu. There is no tray icon: while the widget is hidden, start
     the .exe again to open the window.
  Settings: %LOCALAPPDATA%\WirelessBatteryMonitor\settings.json
  "Start with Windows": entry under HKCU\Software\Microsoft\Windows\CurrentVersion\Run
  To remove: turn off "Start with Windows", quit the app, delete the folder and
  %LOCALAPPDATA%\WirelessBatteryMonitor.
  After moving the folder, start the app once from the new place (the autostart entry follows).
  Updates: when a new version exists, click "Install now" (notification), "Install update"
  (right-click menu of the widget) or "Install" (General → System). The app downloads it, checks it and replaces its files; settings stay.
  New devices: General → Compatibility → "Update devices" fetches only the device support.

MSIX (installed, with a Start menu entry):
  The package is signed with its own (self-signed) certificate. Once:
  1. Double-click WirelessBatteryMonitor.cer → "Install Certificate" → "Local Machine"
     → "Place all certificates in the following store" → "Trusted People".
     Or in an administrator PowerShell:
       Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
  2. Double-click the .msix for your architecture (x64 or arm64) → "Install".
  Updates: "Install now" in the app opens the new .msix in App Installer, your settings are kept.
  Or install the new .msix by hand the same way.

DEUTSCH
-------
Voraussetzungen: Windows 11, x64 oder ARM64.

Portable (ZIP), keine Installation nötig:
  1. ZIP in einen dauerhaften Ordner entpacken, z. B. %LOCALAPPDATA%\Programs\WirelessBatteryMonitor
     (nicht im Download-Ordner lassen, wenn "Mit Windows starten" genutzt wird).
  2. "Wireless Battery Monitor Widget.exe" starten. Meldet Windows SmartScreen
     "Der Computer wurde durch Windows geschützt": "Weitere Informationen" → "Trotzdem ausführen".
  3. Das Widget erscheint in der Taskleiste, sobald ein Gerät seinen Akkustand meldet. Ein Klick
     öffnet das Fenster, ein Rechtsklick ein kurzes Menü. Ein Tray-Symbol gibt es nicht: Solange das
     Widget ausgeblendet ist, die .exe erneut starten, um das Fenster zu öffnen.
  Einstellungen: %LOCALAPPDATA%\WirelessBatteryMonitor\settings.json
  "Mit Windows starten": Eintrag unter HKCU\Software\Microsoft\Windows\CurrentVersion\Run
  Entfernen: "Mit Windows starten" ausschalten, App beenden, Ordner und
  %LOCALAPPDATA%\WirelessBatteryMonitor löschen.
  Nach dem Verschieben des Ordners die App einmal von dort starten (der Autostart-Eintrag folgt).
  Updates: Gibt es eine neue Version, "Jetzt installieren" (Benachrichtigung), "Update installieren"
  (Rechtsklick-Menü des Widgets) oder "Installieren" (Allgemein → System) klicken. Die App lädt sie herunter, prüft sie und ersetzt ihre Dateien; die Einstellungen bleiben.
  Neue Geräte: Allgemein → Kompatibilität → "Geräte aktualisieren" holt nur die Geräteunterstützung.

MSIX (Installation mit Startmenü-Eintrag):
  Das Paket ist mit einem eigenen (selbst signierten) Zertifikat signiert. Einmalig:
  1. WirelessBatteryMonitor.cer doppelklicken → "Zertifikat installieren" → "Lokaler Computer"
     → "Alle Zertifikate in folgendem Speicher speichern" → "Vertrauenswürdige Personen".
     Oder in einer Administrator-PowerShell:
       Import-Certificate -FilePath .\WirelessBatteryMonitor.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
  2. Die .msix für die eigene Architektur (x64 oder arm64) doppelklicken → "Installieren".
  Updates: "Jetzt installieren" in der App öffnet die neue .msix im App Installer, die Einstellungen bleiben.
  Oder die neue .msix wie oben von Hand installieren.

The devices are read with the drivers of BatteryHub by ferloom (GPL-3.0-or-later):
https://github.com/ferloom/Wireless-Device-Battery-Monitor

License / Lizenz: GPL-3.0 (see LICENSE). Source and issues / Quellcode und Fehlermeldungen:
https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget
