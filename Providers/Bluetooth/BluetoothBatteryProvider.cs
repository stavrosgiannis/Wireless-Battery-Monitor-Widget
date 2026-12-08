using System.Collections.Concurrent;
using System.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// Tracks all paired Bluetooth devices (Classic and LE) that are currently connected
/// and reads their battery level.
///
/// Battery level is read first from the PnP property DEVPKEY_Bluetooth_Battery on any
/// device node in the device's container (this is what Windows Settings shows and works
/// for HFP headsets and HID-over-GATT devices alike). If no node has that property and the
/// device is BLE, the GATT Battery Service is read directly as a fallback.
///
/// Everything is event-driven: the association-endpoint watcher reports connects and disconnects, a
/// <see cref="PnpBatteryWatch"/> per connected device reports changes of the PnP battery property, and a
/// <see cref="GattBatterySubscription"/> delivers GATT Battery Level notifications where the PnP property
/// is missing. <see cref="PollInterval"/> is only a safety net.
/// </summary>
internal sealed class BluetoothBatteryProvider : IBatteryProvider
{
    // DEVPKEY_Bluetooth_Battery
    private const string BatteryLevelKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string IsConnectedKey = "System.Devices.Aep.IsConnected";
    private const string ContainerIdKey = "System.Devices.Aep.ContainerId";
    private const string ProtocolIdKey = "System.Devices.Aep.ProtocolId";
    private const string NameKey = "System.ItemNameDisplay";
    private static readonly Guid BluetoothLeProtocolId = new("bb7bb05e-5972-42b5-94fc-76eaa7084d49");

    private readonly ConcurrentDictionary<string, Endpoint> _endpoints = new();
    private readonly ConcurrentDictionary<string, DeviceKind> _kindCache = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    // Per connected device; only touched inside the refresh lock (and in Dispose).
    private readonly Dictionary<Guid, PnpBatteryWatch> _batteryWatches = [];
    private readonly Dictionary<string, GattBatterySubscription?> _gattSubscriptions = []; // null: not supported
    private static readonly TimeSpan EventDebounce = TimeSpan.FromMilliseconds(300);
    private DeviceWatcher? _watcher;
    private Timer? _pollTimer;
    private Timer? _debounceTimer;
    private readonly Lock _debounceGate = new();
    private volatile bool _enumerationCompleted;
    private volatile bool _disposed;
    private IReadOnlyList<WirelessDevice> _devices = [];

    public ProviderInfo Info { get; } = new("bluetooth", "Bluetooth",
        ProviderCapabilities.ConnectionEvents); // neither the PnP property nor GATT tells about charging

    /// <summary>Raised (on a background thread) whenever the device list or a battery value changes.</summary>
    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    /// <summary>Latest snapshot: connected devices, sorted by name. Battery is null when unknown.</summary>
    public IReadOnlyList<WirelessDevice> Devices => _devices;

    /// <summary>Safety-net re-read; battery changes normally arrive through the watchers.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(5);

    public void Start()
    {
        if (_watcher is not null) return;

        string selector =
            $"({BluetoothDevice.GetDeviceSelectorFromPairingState(true)}) OR " +
            $"({BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)})";

        _watcher = DeviceInformation.CreateWatcher(
            selector,
            new[] { IsConnectedKey, ContainerIdKey, ProtocolIdKey },
            DeviceInformationKind.AssociationEndpoint);

        _watcher.Added += (_, info) =>
        {
            _endpoints[info.Id] = Endpoint.From(info);
            RequestRefresh();
        };
        _watcher.Updated += (_, update) =>
        {
            if (_endpoints.TryGetValue(update.Id, out var ep))
            {
                ep.Apply(update.Properties);
                RequestRefresh();
            }
        };
        _watcher.Removed += (sender, update) =>
        {
            _endpoints.TryRemove(update.Id, out _);
            RequestRefresh();
        };
        _watcher.EnumerationCompleted += (_, _) =>
        {
            _enumerationCompleted = true;
            RequestRefresh();
        };
        _watcher.Stopped += (_, _) => Debug.WriteLine("[Bluetooth] DeviceWatcher stopped");

        _debounceTimer = new Timer(_ => _ = RefreshAsync("event"));
        _watcher.Start();
        _pollTimer = new Timer(_ => { if (_enumerationCompleted) _ = RefreshAsync("poll"); }, null, PollInterval, PollInterval);
    }

    /// <summary>Forces an immediate re-read of all battery values.</summary>
    public Task RefreshNowAsync() => RefreshAsync("manual");

    /// <summary>Debounced: a burst of watcher events (connect = several endpoints and nodes) becomes one read.</summary>
    private void RequestRefresh(string reason = "connection")
    {
        // Avoid a burst of refreshes during the initial enumeration.
        if (!_enumerationCompleted || _disposed) return;
        Debug.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [bluetooth] event: {reason}");
        lock (_debounceGate) _debounceTimer?.Change(EventDebounce, Timeout.InfiniteTimeSpan);
    }

    private async Task RefreshAsync(string reason)
    {
        if (_disposed) return;
        await _refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            // A dual-mode device can show up as a Classic and an LE endpoint with the same container.
            var connected = _endpoints.Values
                .Where(e => e.IsConnected)
                .GroupBy(e => e.ContainerId == Guid.Empty ? (object)e.Id : e.ContainerId)
                .Select(g => g.OrderBy(e => e.IsLowEnergy).ToList()) // prefer Classic for naming/kind
                .ToList();

            var result = new List<WirelessDevice>(connected.Count);
            foreach (var group in connected)
            {
                var primary = group[0];
                var kind = await GetKindAsync(primary).ConfigureAwait(false);

                int? battery = null;
                if (primary.ContainerId != Guid.Empty)
                {
                    WatchBattery(primary.ContainerId);
                    battery = await ReadPnpBatteryAsync(primary.ContainerId).ConfigureAwait(false);
                }

                foreach (var le in group.Where(e => e.IsLowEnergy))
                {
                    if (battery is not null) break;
                    battery = await GetGattBatteryAsync(le.Id).ConfigureAwait(false);
                }

                result.Add(new WirelessDevice(
                    primary.Id,
                    primary.Name,
                    kind,
                    primary.IsLowEnergy ? ConnectionType.BluetoothLe : ConnectionType.BluetoothClassic,
                    battery is int percent ? new BatteryState(percent, IsCharging: null) : null));
            }

            result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
            ReleaseWatchers(connected.SelectMany(g => g).ToList());
            Debug.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [bluetooth] read ({reason}): {result.Count} device(s)");

            if (!result.SequenceEqual(_devices))
            {
                _devices = result;
                DevicesChanged?.Invoke(this, result);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Bluetooth] Refresh failed: {ex}");
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static async Task<int?> ReadPnpBatteryAsync(Guid containerId)
    {
        try
        {
            string aqs = $"System.Devices.ContainerId:=\"{containerId:B}\"";
            var nodes = await DeviceInformation.FindAllAsync(aqs, new[] { BatteryLevelKey }, DeviceInformationKind.Device);
            foreach (var node in nodes)
            {
                if (node.Properties.TryGetValue(BatteryLevelKey, out var value) && value is not null)
                    return Math.Clamp(Convert.ToInt32(value), 0, 100);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Bluetooth] PnP read failed for {containerId}: {ex.Message}");
        }
        return null;
    }

    /// <summary>Starts watching the PnP battery property of a connected device. Call inside the refresh lock.</summary>
    private void WatchBattery(Guid containerId)
    {
        if (_batteryWatches.ContainsKey(containerId)) return;
        try
        {
            _batteryWatches[containerId] = new PnpBatteryWatch(containerId, BatteryLevelKey,
                () => RequestRefresh($"PnP battery property changed ({containerId})"));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Bluetooth] Could not watch battery of {containerId}: {ex.Message}");
        }
    }

    /// <summary>
    /// The level from GATT notifications; subscribes on first use. Devices without notifications are read
    /// once per refresh instead. Call inside the refresh lock.
    /// </summary>
    private async Task<int?> GetGattBatteryAsync(string endpointId)
    {
        if (_gattSubscriptions.TryGetValue(endpointId, out var subscription))
            return subscription is not null ? subscription.Level : await ReadGattBatteryAsync(endpointId).ConfigureAwait(false);

        var (created, level) = await GattBatterySubscription.TryCreateAsync(endpointId,
            () => RequestRefresh($"GATT battery notification ({endpointId})")).ConfigureAwait(false);
        _gattSubscriptions[endpointId] = created;
        return level;
    }

    /// <summary>Drops the watchers of devices that are no longer connected. Call inside the refresh lock.</summary>
    private void ReleaseWatchers(IReadOnlyList<Endpoint> connected)
    {
        foreach (var container in _batteryWatches.Keys.Where(c => !connected.Any(e => e.ContainerId == c)).ToList())
        {
            _batteryWatches[container].Dispose();
            _batteryWatches.Remove(container);
        }
        foreach (var id in _gattSubscriptions.Keys.Where(id => !connected.Any(e => e.Id == id)).ToList())
        {
            _gattSubscriptions[id]?.Dispose();
            _gattSubscriptions.Remove(id);
        }
    }

    private static async Task<int?> ReadGattBatteryAsync(string endpointId)
    {
        try
        {
            using var device = await BluetoothLEDevice.FromIdAsync(endpointId);
            if (device is null) return null;

            var servicesResult = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached);
            if (servicesResult.Status != GattCommunicationStatus.Success) return null;

            try
            {
                foreach (var service in servicesResult.Services)
                {
                    var chars = await service.GetCharacteristicsForUuidAsync(
                        GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached);
                    if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) continue;

                    var read = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
                    if (read.Status != GattCommunicationStatus.Success || read.Value.Length == 0) continue;

                    using var reader = DataReader.FromBuffer(read.Value);
                    return Math.Clamp((int)reader.ReadByte(), 0, 100);
                }
            }
            finally
            {
                foreach (var service in servicesResult.Services) service.Dispose();
            }
        }
        catch (Exception ex)
        {
            // HID devices often block the Battery Service for apps; that's expected.
            Debug.WriteLine($"[Bluetooth] GATT read failed for {endpointId}: {ex.Message}");
        }
        return null;
    }

    private async Task<DeviceKind> GetKindAsync(Endpoint ep)
    {
        if (_kindCache.TryGetValue(ep.Id, out var cached)) return cached;

        var kind = DeviceKind.Unknown;
        try
        {
            if (ep.IsLowEnergy)
            {
                using var le = await BluetoothLEDevice.FromIdAsync(ep.Id);
                if (le is not null) kind = BluetoothKindClassifier.FromAppearance(le.Appearance.RawValue);
            }
            else
            {
                using var bt = await BluetoothDevice.FromIdAsync(ep.Id);
                if (bt is not null) kind = BluetoothKindClassifier.FromClassOfDevice(bt.ClassOfDevice.RawValue);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Bluetooth] Could not classify {ep.Name}: {ex.Message}");
        }

        if (kind == DeviceKind.Unknown) kind = BluetoothKindClassifier.FromName(ep.Name);
        _kindCache[ep.Id] = kind;
        return kind;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Event sources first, so no handler touches a disposed timer.
        if (_watcher is { Status: DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted })
            _watcher.Stop();
        _watcher = null;

        // A refresh still running checks _disposed; wait for it briefly so the watchers are not in use.
        bool locked = _refreshLock.Wait(TimeSpan.FromSeconds(2));
        try
        {
            foreach (var watch in _batteryWatches.Values) watch.Dispose();
            _batteryWatches.Clear();
            foreach (var subscription in _gattSubscriptions.Values) subscription?.Dispose();
            _gattSubscriptions.Clear();
        }
        finally
        {
            if (locked) _refreshLock.Release();
        }

        _pollTimer?.Dispose();
        _pollTimer = null;
        lock (_debounceGate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }

    private sealed class Endpoint
    {
        public required string Id { get; init; }
        public required string Name { get; set; }
        public bool IsConnected { get; set; }
        public Guid ContainerId { get; set; }
        public bool IsLowEnergy { get; init; }

        public static Endpoint From(DeviceInformation info)
        {
            var ep = new Endpoint
            {
                Id = info.Id,
                Name = info.Name,
                IsLowEnergy = info.Properties.TryGetValue(ProtocolIdKey, out var p) && p is Guid g && g == BluetoothLeProtocolId,
            };
            ep.Apply(info.Properties);
            return ep;
        }

        public void Apply(IReadOnlyDictionary<string, object> props)
        {
            if (props.TryGetValue(IsConnectedKey, out var c) && c is bool connected) IsConnected = connected;
            if (props.TryGetValue(ContainerIdKey, out var id) && id is Guid container) ContainerId = container;
            if (props.TryGetValue(NameKey, out var n) && n is string name && name.Length > 0) Name = name;
        }
    }
}
