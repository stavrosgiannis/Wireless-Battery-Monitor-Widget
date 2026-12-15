using System.Collections.Concurrent;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>
/// The Bluetooth APIs for <see cref="BluetoothBatteryProvider"/>: endpoint watchers the test drives, PnP and
/// GATT levels from dictionaries, and records of every watch and subscription.
/// </summary>
internal sealed class FakeBluetoothSource : IBluetoothSource
{
    public List<FakeEndpointWatcher> Watchers { get; } = [];

    /// <summary>The watcher the provider created last.</summary>
    public FakeEndpointWatcher Watcher => Watchers[^1];

    /// <summary>When set, the next created watchers throw from Start.</summary>
    public bool FailWatcherStart { get; set; }

    public ConcurrentDictionary<Guid, int?> PnpLevels { get; } = new();

    public ConcurrentDictionary<string, int?> GattLevels { get; } = new();

    /// <summary>LE endpoints that accept a GATT notification subscription.</summary>
    public HashSet<string> GattNotifies { get; } = [];

    public ConcurrentDictionary<string, DeviceKind> Kinds { get; } = new();

    /// <summary>When set, each PnP read waits for one release of this semaphore.</summary>
    public SemaphoreSlim? PnpGate { get; set; }

    /// <summary>Order of the battery reads, e.g. "pnp:{guid}", "gatt:le1", "subscribe:le1".</summary>
    public ConcurrentQueue<string> Calls { get; } = new();

    public List<FakeWatch> PnpWatches { get; } = [];

    public List<FakeGattSubscription> Subscriptions { get; } = [];

    public int PnpReads;
    public int MaxConcurrentReads;
    private int _inFlight;

    public IBluetoothEndpointWatcher CreateEndpointWatcher()
    {
        var watcher = new FakeEndpointWatcher { FailStart = FailWatcherStart };
        Watchers.Add(watcher);
        return watcher;
    }

    public async Task<int?> ReadPnpBatteryAsync(Guid containerId)
    {
        Calls.Enqueue($"pnp:{containerId}");
        Interlocked.Increment(ref PnpReads);
        int now = Interlocked.Increment(ref _inFlight);
        MaxConcurrentReads = Math.Max(MaxConcurrentReads, now);
        try
        {
            if (PnpGate is not null) await PnpGate.WaitAsync();
            return PnpLevels.TryGetValue(containerId, out var level) ? level : null;
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    public IDisposable WatchPnpBattery(Guid containerId, Action onChanged)
    {
        var watch = new FakeWatch(containerId.ToString(), onChanged);
        lock (PnpWatches) PnpWatches.Add(watch);
        return watch;
    }

    public Task<(IGattBatterySubscription? Subscription, int? Level)> SubscribeGattBatteryAsync(string endpointId, Action onChanged)
    {
        Calls.Enqueue($"subscribe:{endpointId}");
        int? level = GattLevels.TryGetValue(endpointId, out var l) ? l : null;
        if (!GattNotifies.Contains(endpointId)) return Task.FromResult<(IGattBatterySubscription?, int?)>((null, level));
        var subscription = new FakeGattSubscription(endpointId, onChanged) { Level = level };
        lock (Subscriptions) Subscriptions.Add(subscription);
        return Task.FromResult<(IGattBatterySubscription?, int?)>((subscription, level));
    }

    public Task<int?> ReadGattBatteryAsync(string endpointId)
    {
        Calls.Enqueue($"gatt:{endpointId}");
        return Task.FromResult(GattLevels.TryGetValue(endpointId, out var level) ? level : null);
    }

    public int ClassifyCalls;

    /// <summary>When set, classifying throws (a device that can't be opened).</summary>
    public bool FailClassify { get; set; }

    public Task<DeviceKind> ClassifyAsync(BluetoothEndpoint endpoint)
    {
        Interlocked.Increment(ref ClassifyCalls);
        if (FailClassify) throw new InvalidOperationException("device busy");
        return Task.FromResult(Kinds.TryGetValue(endpoint.Id, out var kind) ? kind : DeviceKind.Unknown);
    }
}

internal sealed class FakeEndpointWatcher : IBluetoothEndpointWatcher
{
    public event Action<string, string, IReadOnlyDictionary<string, object>>? Added;
    public event Action<string, IReadOnlyDictionary<string, object>>? Updated;
    public event Action<string>? Removed;
    public event Action? EnumerationCompleted;
    public event Action<bool>? Stopped;

    public bool FailStart { get; init; }
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }

    public void Start()
    {
        StartCount++;
        if (FailStart) throw new InvalidOperationException("radio off");
    }

    public void Stop() => StopCount++;

    public void Add(string id, string name, bool connected = true, Guid container = default, bool lowEnergy = false)
    {
        var properties = new Dictionary<string, object>
        {
            [BluetoothEndpoint.IsConnectedKey] = connected,
            [BluetoothEndpoint.ContainerIdKey] = container,
            [BluetoothEndpoint.ProtocolIdKey] = lowEnergy ? BluetoothEndpoint.BluetoothLeProtocolId : Guid.NewGuid(),
        };
        Added?.Invoke(id, name, properties);
    }

    public void Update(string id, Dictionary<string, object> properties) => Updated?.Invoke(id, properties);

    public void Remove(string id) => Removed?.Invoke(id);

    public void Complete() => EnumerationCompleted?.Invoke();

    public void Abort() => Stopped?.Invoke(true);
}

internal sealed class FakeWatch(string target, Action onChanged) : IDisposable
{
    public string Target { get; } = target;
    public bool Disposed { get; private set; }
    public void Raise() => onChanged();
    public void Dispose() => Disposed = true;
}

internal sealed class FakeGattSubscription(string endpointId, Action onChanged) : IGattBatterySubscription
{
    public string EndpointId { get; } = endpointId;
    public int? Level { get; set; }
    public bool Disposed { get; private set; }

    public void Notify(int level)
    {
        Level = level;
        onChanged();
    }

    public void Dispose() => Disposed = true;
}
