# Architecture

The app shows the battery levels of wireless devices in a taskbar pill and in the app window (a
flyout with the tabs "Geräte", "Allgemein" and "Aussehen").
Every device is read by a small helper program with the drivers of the
[BatteryHub](https://github.com/ferloom/Wireless-Device-Battery-Monitor) project ("Devices and BatteryHub"); the app
has no device protocols of its own. The UI only ever sees the list of devices.


Repository layout: everything the app is built from lives in `src/`: the WinUI app project in `src/` itself
and, in `src/Library/`, a class library with everything that needs no WinUI. The unit tests are in `tests/`,
and repository-level files stay at the root.

```
Wireless Battery Monitor Widget.slnx  solution (app, library, tests); global.json pins the SDK floor and opts `dotnet test` into Microsoft.Testing.Platform
Directory.Build.props, .editorconfig  build settings and code style of every project (see "Build settings and code style")
src/                             the app project (WinUI exe): Wireless Battery Monitor Widget.csproj, Package.appxmanifest,
                                 app.manifest, Assets/ (icons; Source/: SVG sources + export.py), Properties/,
                                 build/Versioning.targets, Strings/, and the WinUI / Win32 code below
src/Library/                     the library project (WirelessBatteryMonitor.Library.csproj): model, reading, settings,
                                 updates, diagnostics and the pill's pure logic; no WinUI (see "Projects")
native/device-reader/            the helper program that reads the devices (Rust); native/build.ps1 builds it to native/out/
external/BatteryHub              git submodule: the drivers, at the commit a build from source uses
tests/                           unit tests of the library (see "Tests")
.github/ISSUE_TEMPLATE/          device-request.yml (issue form the app's GitHub link fills)
.github/workflows/               build.yml (compile check + unit tests + Release publish x64/ARM64), release.yml (ZIPs + MSIX on a v* tag)
                                 devices.yml (every hour: builds and publishes BatteryHub's newest commit as a device state)
                                 codeql.yml (code scanning: C# without a build, and the workflows)
.github/dependabot.yml           weekly update PRs for the actions and NuGet packages (minor/patch grouped)
.github/release-files/           README.txt (into the ZIP), notes.md (top of the GitHub release text)
```

`docs/images/` holds the README pictures. Paths in this document are relative to `src/` (app) or
`src/Library/` (library). Namespaces follow the folders and did not change with the split; a few
(`….Services`, `….UI`, `….Interop`) have files in both projects.

**The app** (`src/`): windows, XAML, the pill's context menu, Win32 interop, Windows App SDK services, DI wiring.

```
Program.cs, App.xaml(.cs)        entry point; App builds the container, wires windows, the pill's menu and updates, owns
                                 start / restart / quit and the resume refresh
Composition/
  AppRegistration.cs             DI registration of the app services: AppSettings, NotificationService, BatteryAlerts,
                                 DeviceReportBuilder, UpdateChecker / UpdateInstaller (HTTP clients, app folder,
                                 package kind), UpdateService, UpdateCoordinator, DeviceUpdater; the UI thread's DispatcherQueue
  ProviderRegistration.cs        DI registration of the device reader (DeviceReaderHost, BatteryHubReader) + BatteryMonitor
  PackagingRegistration.cs       settings store, autostart and the folder for fetched device programs, for packaged /
                                 unpackaged (see "Packaging")
UI/                              TaskbarWindow (.Placement.cs: which taskbar and where, .Drag.cs: click
                                 vs. drag across taskbars), TaskbarOccupancy (cached UIA button scans),
                                 TaskbarWindow.Settings.cs (mode, monitor, topmost, hover, interactive,
                                 blink, look, "no room" report), TaskbarWindow.Look.cs (style, plate,
                                 content, one row / two, candidate arrangements), TaskbarWindow.Effects.cs
                                 (connect / disconnect effects, ghosts, pulse), MonitorChoice (monitor list for
                                 the dropdown), FlyoutWindow (the app window: header, tabs, placement), DeviceCard,
                                 PillMenuController (the pill's right-click menu; PillMenuActions: what App
                                 does for it), Glyphs, Strings (resource lookup for code)
  Views/                         one page per tab: DevicesView ("Geräte"), GeneralView ("Allgemein";
                                 .Position/.Notifications/.System/.Compatibility/.Devices.cs), AppearanceView
                                 ("Aussehen"); SettingsStyles.xaml (cards, rows, labels, switches, footer;
                                 merged by both settings views)
  Controls/                      BatteryIcon (+ BatteryGeometry: pixel-snapped icon path, horizontal or
                                 vertical), CursorGrid
Strings/                         de-DE/Resources.resw (default language) and en-US/Resources.resw
Interop/                         Win32: Native (+ .Monitors.cs, .DisplayConfig.cs: monitor names), Taskbars (all taskbars + monitor ids),
                                 TaskbarButtonScanner (UI Automation via vtable calls), PopupMenu (native context menu), SystemTheme
                                 (system / light / dark), SystemSounds (Windows connect / disconnect sounds),
                                 SystemResumeWatcher, WinEventWatcher
Services/                        what needs the Windows App SDK or the UI thread: SingleInstance (AppInstance),
                                 LanguageService (PrimaryLanguageOverride)
  Notifications/                 NotificationService (AppNotificationManager), BatteryAlerts (applies the switches
                                 to BatteryAlertPolicy's verdicts, shows them with texts from Strings, sounds)
  Updates/                       UpdateCoordinator (notifications, starting App Installer / the helper)
```

**The library** (`src/Library/`): no WinUI, no Windows App SDK; Windows Runtime APIs (`Windows.Devices.*`,
`Windows.Storage`, `StartupTask`) and P/Invoke are fine.

```
Core/                            no vendor knowledge
  Devices/                       WirelessDevice, BatteryState, ExtraBattery, DeviceKind, ConnectionType (Bluetooth,
                                 UsbReceiver, BaseStation, UsbCable)
  Providers/                     IBatteryProvider, IBatteryReader, IWatchingBatteryReader + ReaderEvent,
                                 ProviderInfo, ReaderBatteryProvider (events, debounce,
                                 safety poll, change detection for readers)
  Diagnostics/AppLog.cs          the app's log file (see "Logging"), LogLevel
  BatteryMonitor.cs              the list of all devices: one entry per id, one for a device that is there over
                                 Bluetooth and its receiver, sorted
  ValueList.cs                   immutable list with value equality (keeps records comparable)
Providers/BatteryHub/            BatteryHubReader: when to ask the helper program for what
Infrastructure/
  DeviceReader/                  DevicePrograms (the helper programs on this PC: bundled and fetched, names, versions),
                                 DeviceReaderHost (starts the newest, restarts it, switches), DeviceReaderProcess (stdin /
                                 stdout), DeviceReaderReplies (the JSON), DeviceChanges (USB / Bluetooth arrivals and
                                 removals through cfgmgr32)
  Hid/                           NativeHid, HidPath: what the device report needs to list HID collections
Services/                        AppIdentity (packaged?)
  Autostart/                     IAutostartService: StartupTaskAutostart (MSIX), RegistryAutostart (HKCU Run)
  Settings/                      ISettingsStore: LocalSettingsStore (ApplicationData LocalSettings, packaged),
                                 JsonFileSettingsStore (JSON file, unpackaged), AppSettings (+ .Values.cs, .Appearance.cs,
                                 .Updates.cs: typed settings, defaults, Changed event, reset), SettingTypes, and the
                                 setting values the UI renders: TaskbarPillPosition (monitor id, anchor edge + DIP
                                 offset), BatteryLevels (low / critical from the threshold), BatteryLook (levels +
                                 BatteryPalette + orientation); registered in DI (AppRegistration)
  Notifications/                 BatteryAlertPolicy (when to notify: low, full, connect / disconnect, quiet times)
  Updates/                       UpdateChecker, ReleaseInfo, ReleaseVersion, UpdateService, UpdateInstaller,
                                 PortableUpdate + UpdateHelper (the portable file swap), UpdateLog, UpdateErrorText
                                 VerifiedDownload (download + SHA-256, also for device programs)
  Devices/                       DeviceUpdater ("Geräte aktualisieren"), DeviceSearch (search in the supported devices)
  Diagnostics/                   HidInventory, BluetoothInventory, DeviceReport, DeviceReportBuilder, IssueLink
UI/                              the pill's logic without WinUI: TaskbarFreeSpace (free gaps between the shell's
                                 buttons), PillActivity (which timers and animations may run), PillHover (when the
                                 pill steps aside for the cursor), PillMenu (the context menu's entries; strings
                                 passed in), PillOwner (which taskbar owns the pill's window, and when it may change)
Interop/SystemActivity.cs        session locked / display off (the value; SystemResumeWatcher in the app reports it)
```

## Projects

The split between the two projects is the WinUI boundary:

- **`src/Library/WirelessBatteryMonitor.Library.csproj`** (class library, `net10.0-windows10.0.26100.0`, no
  `UseWinUI`, no Windows App SDK package): everything that can run without a window, a dispatcher or the
  Windows App SDK. It builds on any OS (`EnableWindowsTargeting`), so everything in it can be unit-tested,
  and new logic there is testable by default. `IsAotCompatible` turns on the trim and AOT analyzers (the
  app's Release publish is Native AOT), so a problem fails the library's build on any OS instead of the app's
  publish on Windows. Internals are visible to the app and the tests (`InternalsVisibleTo`), so the move
  did not widen any type. Assembly `WirelessBatteryMonitor.Library`, root namespace unchanged.
- **`src/Wireless Battery Monitor Widget.csproj`** (WinUI exe) references the library. The library lives in
  a subfolder of the app project, so the app excludes `Library\**` from its default items
  (`DefaultItemExcludes`); the CI and release commands still build the app project only, and MSBuild builds
  the library with it. Only the app imports `build/Versioning.targets`; the library keeps the default
  assembly version, and `DeviceReportBuilder.AppVersion` reads the version of the entry assembly (the exe).
- **`tests/WirelessBatteryMonitor.Tests.csproj`** references the library only (a WinUI exe can't be
  referenced cleanly by a test project).

Where a file goes: if it needs `Microsoft.UI.*` (XAML, `DispatcherQueue`, windowing), the Windows App SDK
(`Microsoft.Windows.*`: notifications, `AppInstance`, resources, `ApplicationLanguages`) or the app's
strings (`Strings`), it stays in the app. Everything else goes into the library. When app code has logic
worth testing, split the logic out into the library and leave the WinUI part thin (as `PillMenu` /
`PillMenuController`, `BatteryAlertPolicy` / `BatteryAlerts`, `UpdateService` / `UpdateCoordinator`,
`PillActivity` / `TaskbarWindow`, `TaskbarFreeSpace` / `TaskbarOccupancy` do); strings come in as resource
keys or a lookup function.

## Build settings and code style

`Directory.Build.props` (repository root) holds what every project shares: `Nullable`, `ImplicitUsings`,
the .NET analyzers at `AnalysisLevel` `latest-recommended`, `EnforceCodeStyleInBuild` (the IDE rules that
`.editorconfig` sets to warning run in the build too) and `GenerateDocumentationFile` (IDE0005, unused
usings, needs it; it also checks every `cref` and `paramref` of the doc comments). **Warnings are errors**
(`TreatWarningsAsErrors`) in the library and the tests, so the Linux build of the tests is as strict as CI.
NuGet audit warnings (NU1901-NU1904, a new advisory for a package) stay warnings, so a published advisory
does not break every build at once. The app project turns warnings-as-errors and the documentation file off
again: it builds only on Windows, so its warnings are seen on CI only; they stay visible in the build log
without failing it (to be turned on once that log is clean), and no XML file ends up in the MSIX or the ZIP.

`.editorconfig` describes the style the code already has: 4 spaces (2 in XML, JSON and YAML files), UTF-8
without BOM, a final newline, line endings left to `.gitattributes`; usings outside the namespace with
`System.*` first; file-scoped namespaces (a suggestion: a few WinUI code-behind files still use blocks);
private fields `_camelCase`, mutable private static fields `s_camelCase`, constants and static readonly
fields PascalCase; no `this.`, `int` not `Int32`. `var`, braces around one-line guards and expression bodies
are left to judgment (no rule). The build enforces naming (IDE1006), unused usings (IDE0005) and using
placement (IDE0065). Analyzer rules that do not fit are turned off there with the reason: CA1707
(underscores: the root namespace and the sentence-style test names), CA1716 (`ISettingsStore.Set`, C# only),
CA1000 (`ValueList<T>.Empty`), CS1591 / CS1573 (doc comments describe what needs describing, not every
member or parameter). A single justified exception is a `[SuppressMessage]` on the type, with the reason
(`UpdateChecker`: CA1001). Text meant for the device report or a log is formatted
with `CultureInfo.InvariantCulture` (CA1305), so it reads the same on a German and an English Windows.

`dotnet format <project> --verify-no-changes` (library and tests; the app project needs the Windows
tooling to load, `dotnet format whitespace --folder . --verify-no-changes` checks its whitespace on any OS)
reports what the build does not: whitespace, the order of the usings, the BOM, `this.` and `Int32`.
`dotnet format <project>` fixes it.

## Layers and rules

- **Core** defines the model and the provider contract. It references neither WinUI nor a vendor, nor any
  other namespace of the app (only the BCL).
- **Providers** depend on Core and Infrastructure, never on each other or on the UI.
- **Services** (settings, updates, diagnostics, alert policy) depend on Core and Infrastructure, never on the UI
  namespace.
- **Device knowledge** (ids, protocols, names, how long a silent device stays) lives in BatteryHub and
  `native/device-reader`, never in the C# code.
- **UI** depends on Core only (`BatteryMonitor`, `WirelessDevice`) and on `AppSettings`. It does not know
  which provider produced a device. Code and comments are English; every UI string lives in
  `Strings/<language>/Resources.resw` (German is the default and fallback, English the second language):
  XAML uses `x:Uid` (`Key.Property` entries), code uses `Strings.Get` / `Strings.Format`. A new string
  goes into both files.
- The views get what they use through `GeneralViewServices` / `AppearanceViewServices` (settings, the update
  state, the report builder, and callbacks such as the test notification or a restart), never through `App`.
- **Composition** (app) is the only place that creates concrete providers.
- Providers raise `DevicesChanged` on background threads; windows marshal to their dispatcher.
- User settings go through `AppSettings`, never through `ISettingsStore` directly (see below).

The project split enforces the WinUI boundary at compile time (the library has no WinUI to reference).
`tests/Layering/LayeringTests.cs` checks the rest on the compiled library (by reflection over every type's
signatures and the type / member tokens of its IL, so lambdas and async methods count): it references only
the BCL and the Windows Runtime projection (no WinUI, no Windows App SDK, no new package without changing
the test), `Core` references no other namespace of the app, `Infrastructure` only `Core`, a provider only
`Core`, `Infrastructure` and its own folder, and nothing outside `UI` references
`UI`. A violation fails with the list of offending `type -> type` pairs.

## Logging

`Debug.WriteLine` is compiled out of Release builds, so nothing in `src/` calls it directly: every failure
that is caught and skipped goes through `AppLog` (`Core/Diagnostics/AppLog.cs` in the library, used by
both projects):

```
AppLog.Error(category, message)   unexpected failures (usually with the whole exception: {ex})
AppLog.Warn(category, message)    expected-but-notable failures (device busy, setting unreadable; {ex.Message})
AppLog.Info(category, message)    rare state changes worth keeping (listener started, watcher stopped)
AppLog.Trace(category, message)   chatty traces (every read / event): Debug builds' Debug output only
```

Category is the area in PascalCase (`Devices`, `Settings`, a provider's `Info.Id`, ...).
Info and up go to `%LOCALAPPDATA%\WirelessBatteryMonitor\app.log` (inside the package's LocalAppData for
the MSIX build) as `2026-12-15 10:11:12.345 +01:00 WARN  [Devices] message`, continuation lines of a stack
trace indented; every line also goes to the Debug output. At 256 KB the file is renamed to `app.old.log`
(replacing the previous one), so at most two files exist. Writing is locked per log, the file is opened per
line with shared access (the update helper is a second process), and a log that cannot be written is
skipped: logging never throws. Trace lines never reach the file, so a Release build does not write the disk
on every battery event.

The updater writes to its own `update.log` (`UpdateLog`: `Write` for steps, `Fail` for failures; an `AppLog`
with a 64 KB cap), so the few lines of a self-update are not pushed out by device warnings.

Uncaught exceptions are logged before the process goes down: `App.LogUnhandledExceptions` (called first in
`Program.Main`) hooks `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` (logged and
marked observed: a failed fire-and-forget task must not end the app), and `App` hooks
`Application.UnhandledException` (logged; WinUI still ends the app). `OnLaunched` (`async void`) catches and
logs a failed start; when it fails before the pill exists, the app ends instead of running invisibly.

The device report does not include log lines: they can carry device paths and Bluetooth ids, which the report
promises to leave out.

Tests: the test assembly points `AppLog.Default` and `UpdateLog` at a temporary folder (module initializer in
`tests/Core/AppLogTests.cs`); the internal constructor takes the path, the size cap and a `TimeProvider`.

## Tests

`tests/WirelessBatteryMonitor.Tests.csproj` (xUnit v3 on Microsoft.Testing.Platform, opted in by
`global.json`) references the library (`src/Library`) and tests it: Core (merge, change detection, read
scheduling and debounce, merging duplicates, `AppLog`), the device layer (`DevicePrograms`, `DeviceReaderHost`,
`BatteryHubReader` and `DeviceUpdater` with fake helper programs, `FakeDeviceReaders`: fallback, pause after a
failure, switching, checksum, roll-back), `DeviceSearch`, `BatteryAlertPolicy`, `AppSettings` and `JsonFileSettingsStore`, pill
placement math, the issue link and the update check (`ReleaseVersion`, `UpdateChecker` and `ReleaseInfo`
against `FakeHttpHandler` with recorded GitHub answers, `UpdateService`, `UpdateInstaller`, the file swap of
`PortableUpdate` in temporary folders, the helper's command line, `UpdateErrorText`), the pill's context menu
(`PillMenu`, `PillHover`), and the layering of the library itself (`Layering/LayeringTests`, see "Layers and
rules"). The tests see the library's internals (`InternalsVisibleTo`); a new file in the library needs no
change to the test project. The WinUI app (`src/`) is not referenced and not tested. Timers and clocks are
injected as `TimeProvider` (`ReaderBatteryProvider`, `BatteryHubReader`, `DeviceReaderHost`,
`BatteryAlertPolicy`), so tests drive time with `FakeTimeProvider`. Not covered: `WindowsDeviceChanges`. It builds
and runs on any OS: `dotnet test --project tests/WirelessBatteryMonitor.Tests.csproj`. CI runs it after the build
with code coverage, writes xUnit's Markdown report to the job summary and uploads the TRX report and the
Cobertura coverage file as the `test-results` artifact (7 days).
Code coverage comes from `Microsoft.Testing.Extensions.CodeCoverage` (off unless asked for):
`dotnet test --project tests/WirelessBatteryMonitor.Tests.csproj --coverage --coverage-output-format cobertura
--results-directory TestResults` writes a Cobertura file of the library (the test assembly is left out). The
test exe started directly (`dotnet WirelessBatteryMonitor.Tests.dll`) uses xUnit's own console runner, which
has no coverage option: go through `dotnet test`.

`DeviceReaderProgramTests` starts the real helper program from `native/out/win-x64` and reads its replies with the
app's code. It runs where `native/build.ps1` was run on Windows (`build.yml` and `devices.yml` do that first) and is
skipped elsewhere. A runner has no wireless devices, so what a driver reads from real hardware is not tested here.

The helper program has its own tests (`cargo test` in `native/device-reader`, run by `native/build.ps1 -Test` together
with rustfmt and clippy): which devices are shown and for how long, the reply format, the versions and the parsed list
of supported devices. They run on any OS; the drivers themselves only build for Windows. To check that part on Linux:
`cargo clippy --target x86_64-pc-windows-gnu --release -- -D warnings` with mingw-w64.

## App window

`FlyoutWindow` is created once and only hidden. A click on the pill opens it above the pill (centered,
inside that monitor's work area; below the taskbar when the taskbar is at the top), the pill's context menu
("Fenster öffnen") above the pill too; a second start of the app or a notification bottom-right above the
notification area. It always opens on "Geräte" and
closes on Esc, the close button, a second click on the pill, or when it loses focus. Its header has
refresh, "Beenden" (so the app can be ended while the pill is hidden) and close.

```
Header      accent tile, app name, "N Geräte verbunden", refresh, close
SelectorBar Geräte | Allgemein | Aussehen
ScrollViewer → PageHost (top-aligned) → DevicesView | GeneralView | AppearanceView
```

The window is 420 DIP wide; its height is the measured content, at most 620 DIP and never more than
the work area. Pages are top-aligned inside the ScrollViewer, so `PageHost.SizeChanged` reports every
change of the page height (tab switch, expander, devices) and the window follows; taller pages scroll.

`DevicesView` renders one `DeviceCard` per device (icon tile, name, "Verbunden · connection",
charging, extra batteries such as "Akku in der Basis", battery icon and level), an empty state, the
time of the last update and the "Fehlt ein Gerät?" expander, whose button raises
`CompatibilityRequested` (the window switches to "Allgemein" and scrolls to "Kompatibilität").
Live updates keep the card of every
unchanged device (records compare by value) and only move, insert or remove cards, so nothing flickers.

`GeneralView` ("Allgemein") has five cards, each control writing its `AppSettings` property directly
(live, no save button), and a footer "Version X · Sammelt keine Daten. Fragt nur bei GitHub nach neuen Versionen":

- **Widget-Position**: mode (free = draggable, fixed = always the default place; dragging is off),
  monitor (DisplayConfig friendly name, resolution; moves the pill), "kein Platz" warning, reset position.
- **Verhalten**: always on top, hide on hover, interactive (see the pill section).
- **Benachrichtigungen**: threshold (slider, NumberBox and 10/20/50/80, 5–95), master switch and the
  kinds of notification, a test button, "blinken".
- **System**: start with Windows (the startup task, same as the context menu item), "Automatisch nach Updates
  suchen" (switch, last check, "Jetzt prüfen", hint with a link while a newer release exists), language
  (restart hint with "Jetzt neu starten"), reset all settings (with confirmation; keeps autostart).
- **Kompatibilität**: the date of the device state with "Geräte aktualisieren", the search over the supported
  devices, the report preview (expander, "Kopieren") and "Anfrage auf GitHub erstellen".

Both settings views merge `Views/SettingsStyles.xaml`. Its `SwitchStyle` gives the ToggleSwitch the
width of its template (40 DIP switch + 12 DIP gap to the empty content) and moves the gap into the row's
padding with a −12 margin, so switches end where buttons and NumberBoxes end and are never clipped.

`AppearanceView` ("Aussehen") has two cards and the same footer; every control writes its setting live:

- **Erscheinungsbild**: color scheme (system / light / dark: pill and app window), widget style (framed,
  frameless, one capsule per device), visible elements (automatic by room, icon + battery + percent,
  battery + percent, percent only, icon + battery), layout (one row, two rows from three devices on,
  automatic), battery orientation (horizontal / vertical), background opacity 0–100 % (a solid plate in
  the theme's base color behind the pill, for colorful or transparent taskbars).
- **Symbole und Animationen**: icon size (automatic, or 50–150 %; the pill keeps its height, larger icons
  only take the room up to the segment's edge), connect / disconnect effect (none, flash, fade in/out)
  with "Vorschau", Windows sounds on connect / disconnect, battery colors (high / medium / low, each a
  `ColorPicker` in a flyout, "Standard" back to the theme colors; charging stays green).

### Notifications

`NotificationService` wraps `AppNotificationManager` (registered at start; the COM activator is in the
manifest; a click opens the app window). `BatteryAlertPolicy` decides, per device, from `DevicesChanged`
(`BatteryAlerts` then applies the user's switches and shows the notification):

- low battery once per discharge: at or below the threshold while not charging; armed again above
  threshold + 5 (charging alone does not, so a short charge does not repeat it);
- fully charged: charging at 100 %, armed again below 95 %;
- connect / disconnect: not in the first 20 s after start nor 30 s after resume (devices reappear);
- "kein Platz in der Taskleiste": once per run when the pill finds no gap (armed again when switched on).

Texts come from the .resw (title with an emoji for the device kind and the device name).

### Update check

Finds out whether a newer release exists; installing it needs the user's click (see "Self-update" below).
`UpdateChecker` sends one unauthenticated `GET api.github.com/repos/…/releases/latest` (drafts and
pre-releases are never "latest"; 60 requests per hour per IP are allowed) with a User-Agent and the ETag of
the last answer (a 304 does not count against the limit) and compares the tag's Major.Minor.Patch with the
running version (`ReleaseVersion`: a dev build "1.2.3-dev.4" counts as 1.2.3; "0.0.0-dev" never checks).
Every failure (offline, timeout, 403 rate limit, unexpected JSON) is just `Failed`. `UpdateService` runs it
once right at the start of the app (not when "Automatisch nach Updates suchen" is off; "Jetzt prüfen" still
works), with no timer or retry. The start check that finds a release newer than any found before raises
`UpdateFound` once per version (stored); the app shows a notification (master switch applies) with
"Jetzt installieren" and "Was ist neu?" (opens `releases/tag/v<version>`), and the pill's context menu gets
"Update auf X installieren" while it is newer.

`UpdateCoordinator` (`Services/Updates`, created by DI, started by `App`) is the workflow around
`UpdateService`: the notifications (found, failed, restored), "Jetzt installieren" from the notification
and the pill's menu, starting App Installer or the portable helper (then `QuitRequested`, which `App` answers by
quitting), and the steps after an update (mark started, clean-up retries). `UpdateErrorText` maps an
`UpdateInstallError` to its resource key for the notification and the settings panel.

### Self-update

"Jetzt installieren" (notification button, context menu item, or the button in the hint under *Allgemein → System*)
calls `UpdateService.InstallAsync`; nothing is downloaded before that click.

1. `UpdateInstaller` reads `releases/tags/v<version>` and picks the download for this app:
   `WirelessBatteryMonitor-<version>-win-<x64|arm64>.zip` for the portable app, `.msix` for the installed one
   (`AppIdentity.IsPackaged`). Only URLs under this repository's `releases/download/` are accepted.
2. The download is hashed while it is written and compared with the SHA-256 GitHub computed on upload (the
   asset's `digest`) and its size. No digest, or a mismatch: the file is deleted and nothing is installed.
3. **MSIX**: the package goes to `%TEMP%\WirelessBatteryMonitor-update` and is opened, so App Installer
   updates the app. Settings (ApplicationData.LocalSettings) are kept by Windows across package updates.
   The updated app deletes that folder after its start.
4. **Portable**: the ZIP goes to `.update\` in the app's own folder (a folder the user cannot write to, like
   Program Files, fails here with nothing changed) and is unpacked to `.update\app`. The app then starts
   the *new* exe from there with `--apply-update --pid … --app-dir … --exe …` (`UpdateHelper`; Program.Main
   handles it before WinUI starts, without a window) and quits. The helper waits for the old process to
   end, then `PortableUpdate.Apply` moves every top-level file or folder that the new version has from the
   app folder into `.update-backup\` and copies the new one in its place (retrying files that are still
   locked for a moment). Files of the old version that the new one no longer has go to the backup too: those
   named by the old folder's `app-files.txt` or, for releases before that list (1.0.0 to 1.2.3), by
   `LegacyAppFiles` (the names in their ZIPs), such as the .NET runtime files after the switch to Native AOT.
   Anything else in the folder is left alone, and the folder keeps its path, so the
   autostart Run entry and shortcuts stay valid. Settings are in `%LOCALAPPDATA%\WirelessBatteryMonitor`,
   outside the app folder, and never touched.
5. The helper starts the new version with `--updated`; it writes `.update\started` once it runs, and the
   helper ends. If the new version ends before that (or copying failed), the old files are moved back and
   the old version is started with `--update-failed` (it shows a notification). After a successful start
   the new version deletes `.update` and `.update-backup` (retried while the helper still runs from there).
   Each step, and every failure of the check, download or install, is logged to
   `%LOCALAPPDATA%\WirelessBatteryMonitor\update.log` (`UpdateLog`, see "Logging").

The helper's command line is a contract between versions (today's app starts a later release's helper):
keep it working. The first release with this code can only be updated *to* by hand; from then on the app
updates itself.

### Updating the devices

"Geräte aktualisieren" (*Allgemein → Kompatibilität*) calls `DeviceUpdater.UpdateAsync`: a newer helper program
without a new version of the app. Nothing is fetched before that click, and only programs that this repository's
workflow built and tried ("Following BatteryHub").

1. It lists this repository's releases and takes the newest `devices-<version>` that has a program for the app's
   protocol and architecture (`WirelessBatteryMonitor.Devices-p<protocol>-<version>-win-<arch>.exe`). If the newest one
   only has a newer protocol, the row says that the app has to be updated first.
2. The program is downloaded next to the others as `.part` and checked like an update of the app
   (`VerifiedDownload`: size and SHA-256, URLs of this repository only), then renamed.
3. `DeviceReaderHost.SwitchToNewestAsync` ends the running program and starts the new one, which then has to read the
   devices of this PC once. When it does not start, answer or get through that read, its file is deleted and the
   previous one goes on: that one's file is only deleted after the new one's first read.

Fetched programs live outside the app's folder, because that one is read-only for the MSIX and replaced by an update
for the portable app: `%LOCALAPPDATA%\WirelessBatteryMonitor\devices` (portable) or `LocalState\devices` of the package.
When a program fails three reads in a row later on, the next older one takes over until the next start of the app. By
hand, the way back is to delete that folder: then the bundled program is the newest.
The app always starts the newest program of its protocol, bundled or fetched, so an update of the app never brings
back an older device state, and a newer bundled one replaces the fetched one.

### Language

`LanguageService.Apply` sets `PrimaryLanguageOverride` once at start, before any window loads strings:
German "de-DE", English "en-US", "Automatisch" the first of the Windows languages the app has (else
German). Always an explicit tag: clearing a stored override did not bring the Windows language back.
A change needs a restart (`AppInstance.Restart`), which the view offers.

### Device report and GitHub request

`DeviceReportBuilder` collects, in English: app version, Windows version/build, the devices the app
recognizes (with the version of the device state and the BatteryHub commit), USB HID collections of peripheral vendors or with vendor-defined usage pages
(`HidInventory`: VID/PID, manufacturer/product strings, interface, usage page/usage, report lengths;
opened with access 0, never read) and connected Bluetooth devices (`BluetoothInventory`: Classic/LE,
device class or appearance, whether Windows has a battery level). Never serial numbers, paths, addresses,
user or machine names; a person's name in a Bluetooth name becomes "‹Name›". A failing part is reported
as "could not be read" instead of failing the report. `IssueLink` builds
`issues/new?template=device-request.yml` with the form's field ids plus title/body (fallback), cut at a
line end so the URL stays under 7000 characters. Nothing is sent by the app; the browser opens.

## Settings

`AppSettings` (singleton in DI) is the only way the app reads and writes user settings:

- one typed property per setting with a default; what is read is validated and anything invalid reads
  as the default. Stored keys follow `<Area>.<Name>`.
- setters store and raise `Changed` (with one of `AppSettings.Keys`) only when the value really changes;
  windows listen and update live (the pill re-places itself when `PillPosition` changes elsewhere).
- `ResetToDefaults()` puts every stored setting back to its default, raising `Changed` for each.
- Settings owned by Windows are mirrored, not stored: "Mit Windows starten" is the MSIX startup task
  or the Run key (`IAutostartService`, see "Packaging"); `LoadAutostartAsync` / `SetStartWithWindowsAsync` read and change it, and the
  reset leaves it alone.

| Setting | Key(s) | Default |
|---|---|---|
| `PillPosition` | `TaskbarPill.Anchor`, `.OffsetDip`, `.Monitor` (reported as `TaskbarPill.Position`) | null: left of the tray |
| `PillMode` | `TaskbarPill.Mode` | Free |
| `PillMonitorId` | `TaskbarPill.DefaultMonitor` | null: primary |
| `WarnWhenNoRoom` | `TaskbarPill.WarnWhenNoRoom` | on |
| `AlwaysOnTop` | `Behavior.AlwaysOnTop` | on |
| `HideOnHover` | `Behavior.HideOnHover` | off |
| `PillInteractive` | `Behavior.Interactive` | on |
| `LowBatteryThreshold` | `Notifications.LowBatteryThreshold` (5–95) | 20 |
| `NotificationsEnabled` | `Notifications.Enabled` | on |
| `NotifyLowBattery` | `Notifications.LowBattery` | on |
| `NotifyConnection` | `Notifications.Connection` | off |
| `NotifyFullyCharged` | `Notifications.FullyCharged` | off |
| `BlinkWhenLow` | `Notifications.BlinkWhenLow` | off |
| `Language` | `System.Language` | Automatic |
| `StartWithWindows` | startup task, reported as `System.StartWithWindows` | off |
| `Theme` | `Appearance.Theme` | System |
| `PillStyle` | `Appearance.WidgetStyle` | Framed |
| `PillContent` | `Appearance.VisibleElements` | Auto |
| `PillLayout` | `Appearance.Layout` | Auto |
| `BatteryOrientation` | `Appearance.BatteryOrientation` | Horizontal |
| `BackgroundOpacity` | `Appearance.BackgroundOpacity` (0–100) | 0: no plate |
| `IconSizeAuto` / `IconScale` | `Appearance.IconSizeAuto`, `Appearance.IconScale` (50–150) | on / 100 |
| `ConnectionEffect` | `Appearance.ConnectionEffect` | None |
| `ConnectionSound` | `Appearance.ConnectionSound` | off |
| `BatteryColorHigh/Medium/Low` | `Appearance.BatteryColorHigh`, `.BatteryColorMedium`, `.BatteryColorLow` (`#AARRGGBB`) | null: theme text color / orange / red |

A setting at its default is not stored (its key is removed), so changed defaults reach every user who
never touched it.

## Taskbar pill placement

- Every taskbar counts: `Shell_TrayWnd` (primary, with tray) and each `Shell_SecondaryTrayWnd`
  (usually only the clock). The pill is sized for the DPI of the taskbar it is on.
- `TaskbarButtonScanner` asks UI Automation for the bounding rectangles of all buttons on a taskbar
  (Start, Search, Task View, Widgets/Copilot, app buttons, tray icons, chevron, clock, Show desktop).
  `TaskbarOccupancy` runs these scans on a pool thread and caches them per taskbar: at start, when
  taskbars change, on drag start (all taskbars), 0.6 s and 1.2 s after a foreground change (apps
  opening/closing), and every ~10 s otherwise. `TaskbarFreeSpace` turns them into free gaps (4 DIP margin).
- The saved position (stable monitor id from the display device interface path, anchor edge, DIP
  offset) is never changed by the app: when its spot is taken, the pill moves to the nearest free gap
  and returns when room is free again; with no gap wide enough it goes to the default place (left of
  the tray on the primary taskbar). A missing monitor falls back to the primary taskbar.
- Dragging follows the taskbar under the cursor (or the cursor's monitor), only into free gaps.
  Without UI Automation the pill is only kept inside the taskbar.
- The pill hides while a full-screen app covers its own monitor; the app window opens above the pill.
  A foreground window that covers the monitor only counts while the taskbar is covered too (hit-tested at
  three points along it): Start, Search and the Widgets board are screen-sized foreground windows as well,
  but the taskbar stays in front of them.
- Fixed mode ignores the saved position (kept for free mode) and always uses the default place, on the
  monitor chosen in the settings (else the primary). A drag ends by saving that monitor as well.
- Always on top: the pill re-asserts `HWND_TOPMOST` on every placement tick (750 ms), because the taskbar
  comes forward when clicked. Off: it is no longer re-asserted, so the taskbar may cover the pill.
- Start, Search and other shell flyouts: while one is open, Explorer lifts the taskbar out of the desktop
  z-order band (where every ordinary window lives, topmost or not) into the shell's band
  (`ZBID_IMMERSIVE_MOGO`), and no ordinary window gets above it there. With "always on top" the taskbar
  the pill sits on therefore owns the pill's window (`GWLP_HWNDPARENT`): an owned window is lifted along
  and stays above its owner. `PillOwner` (unit-tested) changes the owner only while neither taskbar is
  lifted (`GetWindowBand`, an undocumented user32 export), because a window whose owner changes meanwhile is
  left behind in that band, hidden. A drag keeps the owner until the pill is placed again; after an
  Explorer restart the new taskbar becomes the owner. Owning across processes attaches the input queues of
  the pill's UI thread and Explorer's taskbar thread, so the UI thread must never block.
- Hide on hover: the window hides while the cursor is over its spot (clicks then reach the taskbar) and
  is placed again when the cursor leaves. The pill notices the cursor coming by its pointer events (the
  placement tick as a fallback); only while it is hidden for the cursor does a 100 ms poll watch for it
  leaving. Holding Ctrl keeps it (or brings it back) under the cursor, and it never hides while its menu is
  open (`PillHover`): with no tray icon, that is the way to its clicks and menu with this option on.
- Not interactive: left presses on the pill are ignored (no window, no drag); the right-click menu still works.
- Right click: a native context menu (`PopupMenu`, owned by a hidden helper window because the pill's window
  never activates) with "Fenster öffnen", "Jetzt aktualisieren", "Mit Windows starten", "Position
  zurücksetzen", the update entry while there is one, and "Beenden". It replaced the tray icon, which the app
  no longer has. While the pill is hidden (no device with a level, full-screen app, auto-hidden taskbar), a
  second start of the app or a notification opens the window, which can also quit.
- Colors: orange at or below the threshold, red at or below half of it (at least 5 %), or the colors
  chosen in "Aussehen"; charging is always green. With "blinken" a low device that is not charging
  pulses (opacity 1 → 0.35, 0.9 s) in bursts: 3 pulses when it appears or the pill is shown again, then
  once a minute, never while the pill is hidden (an endless animation keeps DWM composing for hours).
- Battery: the placement tick (750 ms, with the button scans every ~10 s), the hover poll and the pulse
  all pause while the session is locked or the display is off (`SystemResumeWatcher.ActivityChanged`:
  WM_WTSSESSION_CHANGE, GUID_CONSOLE_DISPLAY_STATE) and resume with an immediate placement and scan.
  The placement tick also stops while the pill has no content (a render with content starts it again).
  Which of them may run is decided by `PillActivity` (unit-tested). The tick stays at 750 ms because the
  foreground WinEvent hook does not cover auto-hide, taskbar moves, Explorer restarts, theme switches or
  a full-screen change within the same window (F11).

### Look and arrangement

- The pill is a plate (background at the chosen opacity) around a border whose style comes from
  "Widget-Stil": framed (outline, dividers between devices), frameless, or capsules (one rounded fill per
  device). The theme follows "Farbschema"; with "System" the 750 ms tick re-renders when Windows switches.
- With "Automatisch" content and/or layout, `Arrangements` lists candidates from the widest to the most
  compact (for each content level: one row, then two rows when there are at least three devices). Each
  is measured once per render in the hidden `MeasureHost`. `ResolveArrangedPlacement` tries them in
  that order and shows the first for which a free gap is wide enough, else the most compact one. Every
  placement re-measures, so a taskbar that fills up or frees space switches the arrangement.
- Effects only animate opacity (compositor): "Aufblitzen" two accent highlights, "Einblenden" a fade.
  A device that goes stays as a ghost at its place until its exit animation ends. Nothing plays on the
  first render or while devices come and go after start / resume (`BatteryAlerts.IsQuiet`), which also
  gates the connect / disconnect sounds (one per change).

## Packaging

The same build runs packaged or unpackaged; `AppIdentity.IsPackaged` (GetCurrentPackageFullName) decides
at start, and `PackagingRegistration` picks the implementations:

| | Packaged (MSIX, `dotnet run` / VS dev registration) | Unpackaged (portable ZIP) |
|---|---|---|
| Settings | `LocalSettingsStore` (ApplicationData.LocalSettings) | `JsonFileSettingsStore`: `%LOCALAPPDATA%\WirelessBatteryMonitor\settings.json`, written atomically (temp + replace); an unreadable file is kept as `.bad` |
| Autostart | `StartupTaskAutostart` (manifest startup task) | `RegistryAutostart`: `HKCU\…\CurrentVersion\Run` value `WirelessBatteryMonitor` = quoted exe path (rewritten when the folder moved); a switch-off in Windows Settings (`StartupApproved\Run`) reads as `DisabledByUser` |
| Notifications | `AppNotificationManager.Register()`, activator in the manifest | `Register(displayName, icon)`: the Windows App SDK registers the activator under HKCU for the running exe |
| Fetched device programs | `ApplicationData.LocalFolder\devices` | `%LOCALAPPDATA%\WirelessBatteryMonitor\devices` |
| Version (footer, report) | package version | assembly version (`-p:Version`) |

Language override, single instance (`AppInstance`), restart and the `.pri` strings work the same in both
(unpackaged, `Wireless Battery Monitor Widget.pri` and `Assets\` sit next to the exe).

Builds (`Wireless Battery Monitor Widget.csproj`):

- Windows App SDK: only the component packages `Microsoft.WindowsAppSDK.WinUI`, `.Foundation` and `.Runtime`,
  not the `Microsoft.WindowsAppSDK` metapackage, whose AI, ML (onnxruntime, DirectML), Search, Widgets and
  DWriteCore files would add about 57 MB to every self-contained build. A new Windows App SDK feature may need
  its component package added (the build fails on the missing namespace, not at runtime).
- default: packaged (`EnableMsixTooling`), as Visual Studio and `dotnet run` use it.
- `-p:Portable=true`: `WindowsPackageType=None`, self-contained .NET and Windows App SDK, `Assets\` copied
  next to the exe. `dotnet publish -c Release -p:Platform=x64 -p:Portable=true -p:Version=1.2.3`.
- Self-contained builds (portable, MSIX) keep WinUI's own translations (`<language>\Microsoft.ui.xaml.dll.mui`,
  built-in texts like a text box's context menu) only for `de-DE` and `en-US`, the app's languages, instead of
  86 language folders (`KeepWinUIStringsOfAppLanguagesOnly`); elsewhere WinUI falls back to en-US. `build.yml`
  fails when other language folders show up in the portable output. A portable update removes the old folders
  (`app-files.txt` / `LegacyAppFiles`).
- The helper program from `native/out/<rid>/` goes to `Devices\` next to the exe. When `native/build.ps1` has not been
  run, a build warns (the app then finds no devices) and a publish fails.
- `dotnet publish` (portable ZIP, MSIX) is Native AOT (`PublishAot`): one native exe instead of the .NET
  runtime and the managed DLLs, so less memory and a faster start; the exe's native `.pdb` stays in `obj\`
  (`CopyOutputSymbolsToPublishDirectory=false`). Build, `dotnet run` and F5 still use the JIT. Publishing needs
  the MSVC linker (Visual Studio or Build Tools with "Desktop development with C++", plus the ARM64 build
  tools for ARM64). Both projects set `CsWinRTAotOptimizerEnabled=Auto`: the CsWinRT generator then also
  writes the COM vtables for .NET types handed to WinRT APIs (the `string[]` of property keys for
  `DeviceInformation.CreateWatcher` becomes an `IIterable<string>`); with the default it does not, and the AOT
  app fails with "Failed to create a CCW for object of type 'System.String[]'". XAML gets strings, not app
  objects (the monitor dropdown shows labels and maps the index back), so no app type needs such a wrapper.
- MSIX for a release: `-p:GenerateAppxPackageOnBuild=true -p:WindowsAppSDKSelfContained=true
  -p:AppxPackageSigningEnabled=false`, then `signtool sign` with the PFX (self-contained, so installing
  needs no framework packages). The manifest's `Publisher` must equal the certificate subject.

Version: `src/build/Versioning.targets` (imported by the csproj) takes `-p:Version` when given, otherwise
`git describe` of the latest `v*` tag: `1.2.3` on the tag, `1.2.3-dev.4` four commits later, `0.0.0-dev`
without git or tag. It sets AssemblyVersion/FileVersion/InformationalVersion and stamps the MSIX package
version (`1.2.3.0`, dev builds `1.2.3.4`) into a copy of `Package.appxmanifest` in `obj\versioned\`; the
checked-in manifest keeps a placeholder. The app shows InformationalVersion without the commit
(`DeviceReportBuilder.AppVersion`, settings footer and device report). `build.yml` checks out the full history
so the tag is found and fails when the built package version does not match `git describe`.

`release.yml` ("Run workflow" without input: last `v*` tag + 1 patch, or the chosen `bump` minor/major, or an
exact `version`, which must be higher than the last `v*` tag; or a pushed tag `v1.2.3`): the run creates the tag
itself. Only commits on master are released, and only after the unit tests pass. Per architecture (x64, arm64) a portable
ZIP (`WirelessBatteryMonitor-<version>-win-<arch>.zip` with LICENSE.txt, README.txt and `app-files.txt`, the
list of its top-level files and folders for the next in-app update) and, when the
secrets `MSIX_CERT_PFX_BASE64` / `MSIX_CERT_PASSWORD` exist, a signed `.msix` (package version
`<version>.0`, signed with an RFC 3161 timestamp) plus the public `WirelessBatteryMonitor.cer`; then one
GitHub release with all files and generated notes below `.github/release-files/notes.md`. The release is
created as a draft, gets its files and is published last, so `releases/latest` (the in-app updater) never
shows a release without its downloads. `build.yml` also runs the same portable Release publish (Native AOT)
for x64 and ARM64 on every pull request and keeps the result as the artifact `portable-<arch>` for 7 days, to try a
pull request without building it. `global.json` sets the SDK floor (10.0.100, latest
feature band), which the workflows install via `global-json-file`; the build-tools packages are pinned. Every
action is pinned to a commit SHA with its version as a comment; Dependabot raises both.

## Devices and BatteryHub

BatteryHub is a Windows program in Rust (GPL-3.0-or-later) whose drivers read about 300 device families. Its project
maintains the devices; this app only uses them. What is ours is the way between the drivers and the UI:

```
external/BatteryHub (drivers) → native/device-reader (helper program) → stdin/stdout, JSON → DeviceReaderHost
  → BatteryHubReader → ReaderBatteryProvider → BatteryMonitor → pill, window, notifications
```

**A process of its own**, not a DLL: a driver that crashes or hangs costs one read instead of the app, and the program
can be replaced while the app runs. The app starts it hidden, writes one command per line and gets one line of JSON
back (`native/device-reader/src/main.rs`, `reply.rs`):

| Command | What it does |
|---|---|
| `info` | protocol, version, BatteryHub commit, the supported device families (from BatteryHub's README) |
| `read` | asks every device |
| `rescan` | the same, and looks for paired devices again |
| `quick` | asks only the devices whose state changes soon: headsets, devices that are off or asleep, and a few receivers that report charging late |

Every read answers with all devices to show. The program ends when its input closes, so it never outlives the app, and
has no window, no settings and no network access. It keeps running between reads, because the drivers remember what
they asked when (some headsets drop their link when they are asked too often).

**What it decides itself** (`memory.rs`, `devices.rs`): a device that says it is off disappears at once and comes back
when it answers; one that is only silent (a sleeping mouse) keeps its last level for a while, as in BatteryHub; an
unknown level keeps the last known one.

**Only queries.** Some drivers switch the receiver to another mode before they can read, and the rule of this app is
that reading never changes a device. `skipped.rs` lists those receivers; they are not read, and the search says so.

**Protocol number.** `PROTOCOL` in `reply.rs` and `DevicePrograms.Protocol` belong together. A new field that older
apps can ignore needs no new number; anything else raises both, and older apps are then told to update first.

**Version.** The time of the BatteryHub commit in UTC, `year.month.day.hhmm` (`version.rs`). A change to
`native/device-reader` alone keeps the version, so it reaches users with the next release of the app.

### Following BatteryHub

`devices.yml` runs every hour and needs nobody:

1. `check` compares BatteryHub's newest commit with the published device states. A commit that failed twice is not tried
   again (each failure is one mail from GitHub).
2. `build` builds the helper program with it for x64 and ARM64, starts the x64 one and reads its replies with the app's
   code (`DeviceReaderProgramTests`). `build.rs` fails when the list of supported devices cannot be read any more.
3. `release` publishes both programs as the pre-release `devices-<version>` and keeps the last five. From then on
   "Geräte aktualisieren" offers it.

`release.yml` builds an app release with the newest published device state (`-BatteryHub <commit>`), so a new
installation starts with it. `external/BatteryHub` only decides what `build.yml` and a build from source use; move it
when `native/device-reader` has to follow a change in BatteryHub.

**This is unreviewed code on the users' PCs**, on purpose: the button is meant to bring BatteryHub's newest devices
without anyone here in between. What limits the damage: BatteryHub's code is built only in jobs
that cannot write to the repository and do not see the signing certificate; what does not build or answer is not published; the receivers in `skipped.rs` stay off whatever BatteryHub
does with them (a new driver that switches a receiver is not noticed, though: add it there when it is found); the app
falls back as described under "Updating the devices"; and nothing is fetched without a click. The SHA-256 only proves
that the program is the one this workflow built.

To stop it: Actions → Devices → "Disable workflow", then delete the bad `devices-*` release. When BatteryHub changes a
function that `native/device-reader` uses, the runs fail and the users stay on the last state until that is adapted here;
the push to master then starts the next try.

`devices-*` releases are pre-releases and never "latest", so the app's own update check does not see them.

A device that is missing or read wrongly is fixed in BatteryHub, not here.

## Data flow

1. `App` builds the DI container (`AddBatteryProviders`, `AddAppIdentityServices`, `AddAppServices`) and
   resolves `BatteryMonitor`.
2. `BatteryMonitor.Start()` starts every `IBatteryProvider`; there is one, `ReaderBatteryProvider` around
   `BatteryHubReader`. It reads at start, one read at a time, and only raises `DevicesChanged` when the result differs.
   Poll and event reads never wait for a running read: they are merged into one follow-up read when it ends, so a
   read slower than the interval cannot pile up waiters. A manual refresh still waits, and looks for new devices
   (`IWatchingBatteryReader.RescanOnNextRead`).
3. `BatteryHubReader` picks the command: `rescan` for the first read, after a device change and on a manual refresh,
   `read` once a minute, `quick` every 10 s in between.
   - Device changes come from `WindowsDeviceChanges`, one `CM_Register_Notification` for all interface classes (well
     under a millisecond; a WinRT `DeviceWatcher` costs 80-200 ms). A USB HID or Bluetooth interface that comes or goes
     asks for a read 1 s later. Bluetooth changes during a read are ignored: the read itself connects devices.
   - The answers of a few devices count as input for Windows. While nobody uses the PC, the program leaves those alone,
     so that reading does not keep the PC awake (BatteryHub's `InputWatch`, `mind_the_idle_timer` in `devices.rs`).
4. `DeviceReaderHost` starts the newest helper program on the first read, passes the command on and waits up to a
   minute for the answer. A program that fails, hangs or ends is stopped and started again after 10 s, doubling up to
   10 min; meanwhile the last devices stay. A program that never answers, or fails three reads in a row, makes room for
   the next older one.
5. `BatteryMonitor` raises its own `DevicesChanged`, which the pill and the app window render. It skips the event when
   the list did not change, so the UI never rebuilds for nothing. One physical device that is there twice (a headset
   paired over Bluetooth that is also on its base station) is recognized by kind and name (letters and digits, case
   ignored, with or without the brand in front); the reading that tells more stays (a level, then a charging state;
   ties: the receiver's). Two devices on the same kind of connection are never merged.
6. `App` refreshes everything after resume from sleep (3 s later) and on session unlock (`SystemResumeWatcher`, which
   also reports lock / display off to the pill).

## Another source of devices

Implement `IBatteryReader` (or `IWatchingBatteryReader` with its own events) in `src/Library/Providers/<Name>/` and
register it in the app's `ProviderRegistration` the way `BatteryHubReader` is; `ReaderBatteryProvider` does the
scheduling. Keep the platform calls behind a small interface and take a `TimeProvider`, so it can be tested with fakes. Extra batteries go
into `ExtraBatteries` (a new `ExtraBatteryKind` needs its text in `DeviceCard` / `TaskbarWindow` and both .resw files).
