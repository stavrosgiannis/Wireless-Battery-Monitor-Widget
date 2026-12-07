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
  Providers/                     IBatteryProvider, IBatteryReader, ProviderInfo/Capabilities,
                                 PollingBatteryProvider (timer + change detection for readers)
  BatteryMonitor.cs              merges all providers: dedup by id, sort by kind and name
  ValueList.cs                   immutable list with value equality (keeps records comparable)
Providers/                       one self-contained folder per source
  Bluetooth/                     DeviceWatcher + PnP battery property / GATT fallback
  Logitech/                      HID++ 2.0 channel, battery reader, decoder, receiver table
  SteelSeries/                   Arctis Nova Pro base station reader, product table
Infrastructure/Hid/              shared HID transport: HidDevice (overlapped I/O),
                                 HidDeviceFilter (VID / usage / PIDs), HidPath (id parsing)
UI/                              TaskbarWindow, FlyoutWindow, FlyoutRow, Glyphs
  Controls/                      BatteryIcon (+ BatteryGeometry: pixel-snapped icon path)
Interop/                         Win32: Native, TrayIcon, SystemTheme
Services/                        app services: AutostartService, SingleInstance
```

## Layers and rules

- **Core** defines the model and the provider contract. It references neither WinUI nor a vendor.
- **Providers** depend on Core and Infrastructure, never on each other or on the UI.
- **UI** depends on Core only (`BatteryMonitor`, `WirelessDevice`). It does not know which provider
  produced a device. UI strings are German; code and comments are English.
- **Composition** is the only place that names concrete providers.
- Providers raise `DevicesChanged` on background threads; windows marshal to their dispatcher.

## Data flow

1. `App` builds the DI container (`AddBatteryProviders`) and resolves `BatteryMonitor`.
2. `BatteryMonitor.Start()` starts every `IBatteryProvider`.
   - Event-driven providers (Bluetooth) watch for connects and poll battery values themselves.
   - Polled sources implement `IBatteryReader`; `PollingBatteryProvider` calls them at start and every
     60 s, one read at a time, and only raises `DevicesChanged` when the result differs.
3. `BatteryMonitor` merges all snapshots (dedup by `Id`, sort by kind, then name) and raises its own
   `DevicesChanged`, which the pill, the flyout and the tray tooltip render.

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
4. Register it in `Composition/ProviderRegistration.cs`: `.AddReader<VendorBatteryReader>()`.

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
