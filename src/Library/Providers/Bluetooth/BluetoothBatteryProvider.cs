using System.Collections.Concurrent;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// Tracks all paired Bluetooth devices (Classic and LE) that are currently connected
/// and reads their battery level.
///
/// Battery level is read first from the PnP property DEVPKEY_Bluetooth_Battery on any
/// device node in the device's container (this is what Windows Settings shows and works
/// for HFP headsets and HID-over-GATT devices alike). If no node has that property and the
/// device is BLE, the GATT Battery Service is read directly as a fallback (see <see cref="BluetoothSnapshot"/>).
///
/// Everything is event-driven: the association-endpoint watcher reports connects and disconnects, a
/// PnP battery watch per connected device reports changes of the PnP battery property, and a
/// GATT subscription delivers Battery Level notifications where the PnP property
/// is missing. <see cref="PollInterval"/> is only a safety net.
///
/// Poll and event reads never queue up behind a slow read: they are merged into one follow-up read (see
/// <see cref="RefreshCoalescedAsync"/>). An association-endpoint watcher that Windows aborts is recreated
/// after a short, growing delay (see <see cref="ScheduleWatcherRestart"/>).
///
/// The Windows APIs are behind <see cref="IBluetoothSource"/> (<c>WindowsBluetoothSource</c> in the
/// app) and the timers come from a <see cref="TimeProvider"/>, so the tests drive all of this with fakes.
/// </summary>
internal sealed partial class BluetoothBatteryProvider : IBatteryProvider, IBluetoothDeviceLookup
{
    private static readonly TimeSpan EventDebounce = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan FirstWatcherRestartDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxWatcherRestartDelay = TimeSpan.FromMinutes(5);

    private readonly IBluetoothSource _source;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, BluetoothEndpoint> _endpoints = new();
    private readonly ConcurrentDictionary<string, DeviceKind> _kindCache = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    // Per connected device; only touched inside the refresh lock (and in Dispose).
    private readonly Dictionary<Guid, IDisposable> _batteryWatches = [];
    private readonly Dictionary<string, IGattBatterySubscription?> _gattSubscriptions = []; // null: not supported
    // The current watcher; replaced when an aborted one is recreated. Swapped under _watcherGate.
    private volatile IBluetoothEndpointWatcher? _watcher;
    private readonly Lock _watcherGate = new();
    private int _watcherFailures; // restarts in a row without a completed enumeration; under _watcherGate
    private IBluetoothEndpointWatcher? _failedWatcher; // the one the restart timer replaces; under _watcherGate
    // 1 when a poll or event read was asked for while the refresh lock was busy (Interlocked).
    private int _pending;
    private ITimer? _pollTimer;
    private ITimer? _debounceTimer;
    private ITimer? _restartTimer; // one-shot, armed by ScheduleWatcherRestart; under _watcherGate
    private readonly Lock _debounceGate = new();
    private volatile bool _enumerationCompleted;
    private volatile bool _disposed;
    private IReadOnlyList<WirelessDevice> _devices = [];

    /// <param name="source">The Bluetooth APIs (a fake in tests).</param>
    /// <param name="time">Clock for the poll, debounce and restart timers; the system clock by default.</param>
    internal BluetoothBatteryProvider(IBluetoothSource source, TimeProvider? time = null)
    {
        _source = source;
        _time = time ?? TimeProvider.System;
    }

    public ProviderInfo Info { get; } = new("bluetooth", "Bluetooth",
        ProviderCapabilities.ConnectionEvents); // neither the PnP property nor GATT tells about charging

    /// <summary>Raised (on a background thread) whenever the device list or a battery value changes.</summary>
    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    /// <summary>Latest snapshot: connected devices, sorted by name. Battery is null when unknown.</summary>
    public IReadOnlyList<WirelessDevice> Devices => _devices;

    /// <summary>Safety-net re-read; battery changes normally arrive through the watchers.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long <see cref="Dispose"/> waits for a running read before leaving the cleanup to it.</summary>
    internal TimeSpan DisposeWait { get; init; } = TimeSpan.FromSeconds(2);

    public void Start()
    {
        if (_watcher is not null) return;

        _debounceTimer = _time.CreateTimer(_ => _ = RefreshCoalescedAsync("event"), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        lock (_watcherGate)
        {
            _restartTimer = _time.CreateTimer(_ => RestartWatcher(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            StartWatcher();
        }
        _pollTimer = _time.CreateTimer(_ => { if (_enumerationCompleted) _ = RefreshCoalescedAsync("poll"); },
            null, PollInterval, PollInterval);
    }

    /// <summary>
    /// Creates and starts the association-endpoint watcher. After an abort the new watcher enumerates all
    /// endpoints again: the known ones are kept (so reads keep working meanwhile) and, once it is done,
    /// the ones it did not report are dropped. Call under <see cref="_watcherGate"/>.
    /// </summary>
    private void StartWatcher()
    {
        var watcher = _source.CreateEndpointWatcher();
        bool restart = _watcher is not null;
        var seen = new ConcurrentDictionary<string, byte>();
        // Events of a replaced watcher are ignored.
        bool IsCurrent() => ReferenceEquals(watcher, _watcher) && !_disposed;

        watcher.Added += (id, name, properties) =>
        {
            if (!IsCurrent()) return;
            seen[id] = 0;
            _endpoints[id] = BluetoothEndpoint.From(id, name, properties);
            RequestRefresh();
        };
        watcher.Updated += (id, properties) =>
        {
            if (!IsCurrent()) return;
            if (_endpoints.TryGetValue(id, out var ep))
            {
                ep.Apply(properties);
                RequestRefresh();
            }
        };
        watcher.Removed += id =>
        {
            if (!IsCurrent()) return;
            seen.TryRemove(id, out _);
            _endpoints.TryRemove(id, out _);
            RequestRefresh();
        };
        watcher.EnumerationCompleted += () =>
        {
            if (!IsCurrent()) return;
            lock (_watcherGate) _watcherFailures = 0;
            if (restart)
            {
                foreach (var id in _endpoints.Keys.Where(id => !seen.ContainsKey(id)).ToList())
                    _endpoints.TryRemove(id, out _);
                AppLog.Info("Bluetooth", "DeviceWatcher restarted");
            }
            _enumerationCompleted = true;
            RequestRefresh(restart ? "watcher restarted" : "connection");
        };
        watcher.Stopped += aborted =>
        {
            AppLog.Info("Bluetooth", $"DeviceWatcher stopped ({(aborted ? "Aborted" : "Stopped")})");
            if (aborted) ScheduleWatcherRestart(watcher);
        };

        _watcher = watcher;
        try
        {
            watcher.Start();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Bluetooth", $"DeviceWatcher could not start: {ex.Message}");
            ScheduleWatcherRestart(watcher);
        }
    }

    /// <summary>
    /// Recreates an aborted watcher after 5 s, doubling up to 5 min while it keeps failing. Without this a
    /// single abort would leave the provider blind to connects and disconnects until the app restarts.
    /// </summary>
    private void ScheduleWatcherRestart(IBluetoothEndpointWatcher failed)
    {
        TimeSpan delay;
        lock (_watcherGate)
        {
            if (_disposed || !ReferenceEquals(_watcher, failed)) return;
            delay = TimeSpan.FromTicks(Math.Min(MaxWatcherRestartDelay.Ticks,
                FirstWatcherRestartDelay.Ticks << Math.Min(_watcherFailures, 10)));
            _watcherFailures++;
            _failedWatcher = failed;
            _restartTimer?.Change(delay, Timeout.InfiniteTimeSpan);
        }
        AppLog.Warn("Bluetooth", $"Restarting DeviceWatcher in {delay.TotalSeconds:0} s");
    }

    /// <summary>The restart timer: replaces the failed watcher unless it was replaced (or disposed) meanwhile.</summary>
    private void RestartWatcher()
    {
        lock (_watcherGate)
        {
            var failed = _failedWatcher;
            _failedWatcher = null;
            if (_disposed || failed is null || !ReferenceEquals(_watcher, failed)) return;
            StartWatcher();
        }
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
        AppLog.Trace("Bluetooth", $"event: {reason}");
        lock (_debounceGate) _debounceTimer?.Change(EventDebounce, Timeout.InfiniteTimeSpan);
    }

    /// <summary>One read of all devices. Call under the refresh lock.</summary>
    private async Task RefreshLockedAsync(string reason)
    {
        try
        {
            if (_disposed) return;
            var snapshot = await BluetoothSnapshot.BuildAsync(_endpoints.Values, this).ConfigureAwait(false);
            ReleaseWatchers(snapshot.Connected);
            var result = snapshot.Devices;
            AppLog.Trace("Bluetooth", $"read ({reason}): {result.Count} device(s)");

            if (!result.SequenceEqual(_devices))
            {
                _devices = result;
                DevicesChanged?.Invoke(this, result);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Bluetooth", $"Refresh failed: {ex}");
        }
        finally
        {
            // Dispose may have given up waiting for this read; then the cleanup is ours (we hold the lock).
            if (_disposed) DisposeWatches();
        }
    }

    /// <summary>Watches the PnP battery property of the container, then reads it. Call inside the refresh lock.</summary>
    Task<int?> IBluetoothDeviceLookup.GetPnpBatteryAsync(Guid containerId)
    {
        WatchBattery(containerId);
        return _source.ReadPnpBatteryAsync(containerId);
    }

    /// <summary>Starts watching the PnP battery property of a connected device. Call inside the refresh lock.</summary>
    private void WatchBattery(Guid containerId)
    {
        if (_batteryWatches.ContainsKey(containerId)) return;
        try
        {
            _batteryWatches[containerId] = _source.WatchPnpBattery(containerId,
                () => RequestRefresh($"PnP battery property changed ({containerId})"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("Bluetooth", $"Could not watch battery of {containerId}: {ex.Message}");
        }
    }

    /// <summary>
    /// The level from GATT notifications; subscribes on first use. Devices without notifications are read
    /// once per refresh instead. Call inside the refresh lock.
    /// </summary>
    async Task<int?> IBluetoothDeviceLookup.GetGattBatteryAsync(string endpointId)
    {
        if (_gattSubscriptions.TryGetValue(endpointId, out var subscription))
            return subscription is not null ? subscription.Level : await _source.ReadGattBatteryAsync(endpointId).ConfigureAwait(false);

        var (created, level) = await _source.SubscribeGattBatteryAsync(endpointId,
            () => RequestRefresh($"GATT battery notification ({endpointId})")).ConfigureAwait(false);
        _gattSubscriptions[endpointId] = created;
        return level;
    }

    /// <summary>Drops the watchers of devices that are no longer connected. Call inside the refresh lock.</summary>
    private void ReleaseWatchers(IReadOnlyList<BluetoothEndpoint> connected)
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

    /// <summary>
    /// The kind from the device (LE appearance, Classic class of device), else from the name; cached per
    /// endpoint. A failure is not cached: the name is used for now and the device asked again next time.
    /// </summary>
    async Task<DeviceKind> IBluetoothDeviceLookup.GetKindAsync(BluetoothEndpoint ep)
    {
        if (_kindCache.TryGetValue(ep.Id, out var cached)) return cached;

        DeviceKind kind;
        try
        {
            kind = await _source.ClassifyAsync(ep).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Probably transient (device busy, just disconnecting): use the name for now but ask again next
            // time instead of caching the guess for good.
            AppLog.Warn("Bluetooth", $"Could not classify {ep.Name}: {ex.Message}");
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
            _watcher?.Stop();
            _watcher = null;
            _restartTimer?.Dispose();
            _restartTimer = null;
        }

        // A refresh still running checks _disposed; wait for it briefly so the watchers are not in use. The
        // dictionaries are not thread-safe: if the read is still running after that, it cleans up itself
        // when it ends (it sees _disposed), so they are never touched from two threads at once.
        if (_refreshLock.Wait(DisposeWait))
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
            AppLog.Info("Bluetooth", "Dispose: a read is still running; it releases the watches when done");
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
}
