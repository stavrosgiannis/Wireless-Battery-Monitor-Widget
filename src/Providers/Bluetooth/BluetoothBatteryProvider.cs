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
///
/// Poll and event reads never queue up behind a slow read: they are merged into one follow-up read (see
/// <see cref="RefreshCoalescedAsync"/>). An association-endpoint watcher that Windows aborts is recreated
/// after a short, growing delay (see <see cref="ScheduleWatcherRestart"/>).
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
    private static readonly TimeSpan FirstWatcherRestartDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxWatcherRestartDelay = TimeSpan.FromMinutes(5);
    // The current watcher; replaced when an aborted one is recreated. Swapped under _watcherGate.
    private volatile DeviceWatcher? _watcher;
    private readonly Lock _watcherGate = new();
    private int _watcherFailures; // restarts in a row without a completed enumeration; under _watcherGate
    // 1 when a poll or event read was asked for while the refresh lock was busy (Interlocked).
    private int _pending;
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

        _debounceTimer = new Timer(_ => _ = RefreshCoalescedAsync("event"));
        lock (_watcherGate) StartWatcher();
        _pollTimer = new Timer(_ => { if (_enumerationCompleted) _ = RefreshCoalescedAsync("poll"); }, null, PollInterval, PollInterval);
    }

    /// <summary>
    /// Creates and starts the association-endpoint watcher. After an abort the new watcher enumerates all
    /// endpoints again: the known ones are kept (so reads keep working meanwhile) and, once it is done,
    /// the ones it did not report are dropped. Call under <see cref="_watcherGate"/>.
    /// </summary>
    private void StartWatcher()
    {
        string selector =
            $"({BluetoothDevice.GetDeviceSelectorFromPairingState(true)}) OR " +
            $"({BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)})";

        var watcher = DeviceInformation.CreateWatcher(
            selector,
            new[] { IsConnectedKey, ContainerIdKey, ProtocolIdKey },
            DeviceInformationKind.AssociationEndpoint);
        bool restart = _watcher is not null;
        var seen = new ConcurrentDictionary<string, byte>();
        // Events of a replaced watcher are ignored.
        bool IsCurrent() => ReferenceEquals(watcher, _watcher) && !_disposed;

        watcher.Added += (_, info) =>
        {
            if (!IsCurrent()) return;
            seen[info.Id] = 0;
            _endpoints[info.Id] = Endpoint.From(info);
            RequestRefresh();
        };
        watcher.Updated += (_, update) =>
        {
            if (!IsCurrent()) return;
            if (_endpoints.TryGetValue(update.Id, out var ep))
            {
                ep.Apply(update.Properties);
                RequestRefresh();
            }
        };
        watcher.Removed += (sender, update) =>
        {
            if (!IsCurrent()) return;
            seen.TryRemove(update.Id, out _);
            _endpoints.TryRemove(update.Id, out _);
            RequestRefresh();
        };
        watcher.EnumerationCompleted += (_, _) =>
        {
            if (!IsCurrent()) return;
            lock (_watcherGate) _watcherFailures = 0;
            if (restart)
            {
                foreach (var id in _endpoints.Keys.Where(id => !seen.ContainsKey(id)).ToList())
                    _endpoints.TryRemove(id, out _);
                Debug.WriteLine("[Bluetooth] DeviceWatcher restarted");
            }
            _enumerationCompleted = true;
            RequestRefresh(restart ? "watcher restarted" : "connection");
        };
        watcher.Stopped += (_, _) =>
        {
            Debug.WriteLine($"[Bluetooth] DeviceWatcher stopped ({watcher.Status})");
            if (watcher.Status == DeviceWatcherStatus.Aborted) ScheduleWatcherRestart(watcher);
        };

        _watcher = watcher;
        try
        {
            watcher.Start();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Bluetooth] DeviceWatcher could not start: {ex.Message}");
            ScheduleWatcherRestart(watcher);
        }
    }

    /// <summary>
    /// Recreates an aborted watcher after 5 s, doubling up to 5 min while it keeps failing. Without this a
    /// single abort would leave the provider blind to connects and disconnects until the app restarts.
    /// </summary>
    private void ScheduleWatcherRestart(DeviceWatcher failed)
    {
        TimeSpan delay;
        lock (_watcherGate)
        {
            if (_disposed || !ReferenceEquals(_watcher, failed)) return;
            delay = TimeSpan.FromTicks(Math.Min(MaxWatcherRestartDelay.Ticks,
                FirstWatcherRestartDelay.Ticks << Math.Min(_watcherFailures, 10)));
            _watcherFailures++;
        }
        Debug.WriteLine($"[Bluetooth] Restarting DeviceWatcher in {delay.TotalSeconds:0} s");
        _ = Task.Delay(delay).ContinueWith(_ =>
        {
            lock (_watcherGate)
            {
                if (_disposed || !ReferenceEquals(_watcher, failed)) return;
                StartWatcher();
            }
        }, TaskScheduler.Default);
    }

    /// <summary>Forces an immediate re-read of all battery values; waits for a read that is running.</summary>
    public async Task RefreshNowAsync()
    {
        if (_disposed) return;
        await _refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await RefreshLockedAsync("manual").ConfigureAwait(false);
        }
        finally
        {
            ReleaseRefreshLock();
        }
    }

    /// <summary>
    /// A read for a timer (poll or debounced event). It never waits for the lock: when a read is slower than
    /// the timers (a hanging GATT or PnP call) each tick would add a waiter and they would all run back to
    /// back. Instead the request is marked pending and the lock holder runs exactly one follow-up read.
    /// </summary>
    private Task RefreshCoalescedAsync(string reason)
    {
        // Mark first, then try the lock: either we get it, or the holder sees the mark after its release.
        Interlocked.Exchange(ref _pending, 1);
        return RunPendingAsync(reason);
    }

    /// <summary>Runs pending reads while there are any and the lock is free; never waits for the lock.</summary>
    private async Task RunPendingAsync(string reason)
    {
        while (!_disposed && Volatile.Read(ref _pending) == 1 && _refreshLock.Wait(0))
        {
            try
            {
                if (Interlocked.Exchange(ref _pending, 0) == 1)
                    await RefreshLockedAsync(reason).ConfigureAwait(false);
            }
            finally
            {
                _refreshLock.Release();
            }
            reason = "pending";
        }
    }

    /// <summary>Releases the lock after a manual read, then runs a poll or event read asked for meanwhile.</summary>
    private void ReleaseRefreshLock()
    {
        _refreshLock.Release();
        if (Volatile.Read(ref _pending) == 1 && !_disposed) _ = RunPendingAsync("pending");
    }

    /// <summary>Debounced: a burst of watcher events (connect = several endpoints and nodes) becomes one read.</summary>
    private void RequestRefresh(string reason = "connection")
    {
        // Avoid a burst of refreshes during the initial enumeration.
        if (!_enumerationCompleted || _disposed) return;
        Debug.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [bluetooth] event: {reason}");
        lock (_debounceGate) _debounceTimer?.Change(EventDebounce, Timeout.InfiniteTimeSpan);
    }

    /// <summary>One read of all devices. Call under the refresh lock.</summary>
    private async Task RefreshLockedAsync(string reason)
    {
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
            // Dispose may have given up waiting for this read; then the cleanup is ours (we hold the lock).
            if (_disposed) DisposeWatches();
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
            // Probably transient (device busy, just disconnecting): use the name for now but ask again next
            // time instead of caching the guess for good.
            Debug.WriteLine($"[Bluetooth] Could not classify {ep.Name}: {ex.Message}");
            return BluetoothKindClassifier.FromName(ep.Name);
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
        lock (_watcherGate)
        {
            if (_watcher is { Status: DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted } watcher)
                watcher.Stop();
            _watcher = null;
        }

        // A refresh still running checks _disposed; wait for it briefly so the watchers are not in use. The
        // dictionaries are not thread-safe: if the read is still running after that, it cleans up itself
        // when it ends (it sees _disposed), so they are never touched from two threads at once.
        if (_refreshLock.Wait(TimeSpan.FromSeconds(2)))
        {
            try
            {
                DisposeWatches();
            }
            finally
            {
                _refreshLock.Release();
            }
        }
        else
        {
            Debug.WriteLine("[Bluetooth] Dispose: a read is still running; it releases the watches when done");
        }

        _pollTimer?.Dispose();
        _pollTimer = null;
        lock (_debounceGate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }

    /// <summary>Stops all per-device PnP watches and GATT subscriptions. Call under the refresh lock.</summary>
    private void DisposeWatches()
    {
        foreach (var watch in _batteryWatches.Values) watch.Dispose();
        _batteryWatches.Clear();
        foreach (var subscription in _gattSubscriptions.Values) subscription?.Dispose();
        _gattSubscriptions.Clear();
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
