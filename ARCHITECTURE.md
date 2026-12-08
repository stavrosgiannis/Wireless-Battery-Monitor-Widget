# Architecture

The app shows the battery levels of wireless devices in a taskbar pill and a tray flyout.
Battery data comes from independent **providers** (one per technology or vendor protocol);
the UI only ever sees the merged device list.

```
Program.cs, App.xaml(.cs)        entry point, composition, tray menu, app lifetime
Composition/
  ProviderRegistration.cs        DI registration of all providers + BatteryMonitor
Core/                            no WinUI, no vendor knowledge
  Devices/                       WirelessDevice, BatteryState, ExtraBattery, DeviceKind, ConnectionType
  Providers/                     IBatteryProvider, IBatteryReader, IWatchingBatteryReader + ReaderEvent,
                                 ProviderInfo/Capabilities, ReaderBatteryProvider (events, debounce,
                                 safety poll, change detection for readers)
  BatteryMonitor.cs              merges all providers: dedup by id, sort by kind and name
  ValueList.cs                   immutable list with value equality (keeps records comparable)
Providers/                       one self-contained folder per source
  Bluetooth/                     endpoint watcher, PnP battery property watch / GATT notifications
  Logitech/                      HID++ 2.0 channel, notification parser + listeners, battery reader
                                 (.Events.cs: watchers), decoder, receiver table
  SteelSeries/                   Arctis Nova Pro base station reader (.Events.cs: watchers), product table
Infrastructure/Hid/              shared HID transport: HidDevice (overlapped I/O), HidDeviceFilter
                                 (VID / usage / PIDs), HidPath (id parsing), HidDeviceWatcher (arrival /
                                 removal), HidInputListener (own handle, pushes input reports)
UI/                              TaskbarWindow (.Placement.cs: which taskbar and where, .Drag.cs: click
                                 vs. drag across taskbars), TaskbarPillPosition (+ Settings: monitor id,
                                 anchor edge + DIP offset), TaskbarOccupancy (cached UIA button scans),
                                 TaskbarFreeSpace (free gaps between the shell's buttons),
                                 FlyoutWindow, FlyoutRow, Glyphs
  Controls/                      BatteryIcon (+ BatteryGeometry: pixel-snapped icon path), CursorGrid
Interop/                         Win32: Native (+ .Monitors.cs), Taskbars (all taskbars + monitor ids),
                                 TaskbarButtonScanner (UI Automation via vtable calls), TrayIcon, SystemTheme
Services/                        app services: AutostartService, SingleInstance
  Settings/                      ISettingsStore + LocalSettingsStore (ApplicationData LocalSettings,
                                 in memory when unpackaged); registered in DI by App
```

## Layers and rules

- **Core** defines the model and the provider contract. It references neither WinUI nor a vendor.
- **Providers** depend on Core and Infrastructure, never on each other or on the UI.
- **UI** depends on Core only (`BatteryMonitor`, `WirelessDevice`). It does not know which provider
  produced a device. UI strings are German; code and comments are English.
- **Composition** is the only place that names concrete providers.
- Providers raise `DevicesChanged` on background threads; windows marshal to their dispatcher.
- User settings go through `ISettingsStore` (keys `<Area>.<Name>`); typed wrappers such as
  `TaskbarPillPositionSettings` validate what they read and treat anything invalid as "not set".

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
- The pill hides while a full-screen app covers its own monitor; the flyout opens above the pill.

## Data flow

1. `App` builds the DI container (`AddBatteryProviders`) and resolves `BatteryMonitor`.
2. `BatteryMonitor.Start()` starts every `IBatteryProvider`.
   - Event-driven providers (Bluetooth) run their own watchers.
   - HID sources implement `IBatteryReader`; `ReaderBatteryProvider` reads them at start, one read at a
     time, and only raises `DevicesChanged` when the result differs. A reader that also implements
     `IWatchingBatteryReader` raises `ReaderEvent`s: `RefreshRequested` (debounced: a burst becomes one
     read) or `DeviceUpdated` (new values pushed by the hardware, applied without any I/O). Such readers
     are only polled at their `SafetyPollInterval`; plain readers every 60 s.
   - `App` refreshes everything after resume from sleep (3 s later) and on session unlock.
3. `BatteryMonitor` merges all snapshots (dedup by `Id`, sort by kind, then name) and raises its own
   `DevicesChanged`, which the pill, the flyout and the tray tooltip render.
   It skips the event when the merged list did not change, so the UI never rebuilds for nothing.

## Events per provider

| Provider | Events | Safety poll |
|---|---|---|
| Bluetooth | AEP watcher: connect / disconnect. Per connected device a `PnpBatteryWatch` (Device-kind watcher on its container, Updated on DEVPKEY_Bluetooth_Battery). BLE without that property: GATT Battery Level notifications. | 5 min |
| Logitech | `HidDeviceWatcher`: receiver / cable device plugged in or out (also LIGHTSPEED ↔ cable switch). `HidppListeners`: receiver link notifications (0x41, after enabling register 0x00 wireless notifications) and battery broadcasts (event 0 of 0x1004 / 0x1000 / 0x1001), applied directly. | 5 min |
| SteelSeries | `HidDeviceWatcher`: base station plugged in or out. A listener on the status collection re-reads on any unsolicited report; the base was not seen to push battery or charging changes, hence the short poll. | 30 s |

Listeners open their own HID handles. Windows gives every handle a copy of each input report, so the
request/response channels (`HidppChannel`, the SteelSeries query) keep their own handles and never race
with a listener; listeners skip answers (HID++: software id ≠ 0). Pending reads are overlapped I/O and
watchers are PnP notifications: nothing runs while nothing happens. A removed device ends its listener;
the next read (triggered by the removal, or by the ended listener itself, which notices an unplug
about 2 s before PnP does) closes or reopens listeners. Every watcher and listener is
disposed with its provider when the DI container is disposed on exit.

## How to add a new provider

**A HID dongle / headset base (Razer, Corsair, another SteelSeries protocol, …)**

1. Create `Providers/<Vendor>/`.
2. Add a device table (`<Vendor>Devices.cs`) with the vendor id and one `HidDeviceFilter`
   per HID collection you talk to (usage page / usage, supported product ids).
3. Implement `IBatteryReader` (`<Vendor>BatteryReader.cs`):
   - `Info`: id (lower case), display name, capabilities (`ChargingState`, `ExtraBatteries`, …).
   - `ReadAllAsync`: `HidDevice.FindAsync(filter)`, `HidDevice.TryOpen`, request/response with a
     timeout, return one `WirelessDevice` per connected device. Catch I/O errors per device; return
     the last known value for a sleeping device if the protocol allows it.
   - Use a stable, globally unique `Id` (the HID path works) and put extra batteries into
     `ExtraBatteries` (add an `ExtraBatteryKind` + German text in `FlyoutRow` / `TaskbarWindow`
     only if a new kind is needed).
4. Optional: implement `IWatchingBatteryReader` with a `HidDeviceWatcher` for plug in / out and, if the
   device pushes reports, an `HidInputListener`; raise `ReaderEvent`s and choose a `SafetyPollInterval`.
5. Register it in `Composition/ProviderRegistration.cs`: `.AddReader<VendorBatteryReader>()`.

Nothing in `Core` or `UI` changes.

**A source with its own events (another Bluetooth stack, a vendor SDK, a service)**

Implement `IBatteryProvider` directly (see `BluetoothBatteryProvider`) and register it with
`.AddProvider<T>()`.

**A new device of a supported vendor**

Logitech: every HID++ device is found automatically; a new receiver family only needs an entry in
`LogitechDevices.ReceiverFamilies`. SteelSeries: add the product id to
`SteelSeriesDevices.NovaProBaseStations` if it speaks the same protocol.

## Later: enabling / disabling providers

Every provider has a stable `ProviderInfo.Id`, and `BatteryMonitor.Providers` lists them.
A settings switch would filter the registered `IBatteryProvider`s by id before `BatteryMonitor`
is created (or skip `Start()` for disabled ones); providers themselves need no change.
