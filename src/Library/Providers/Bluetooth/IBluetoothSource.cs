using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// The Windows Bluetooth APIs <see cref="BluetoothBatteryProvider"/> uses, behind a seam free of WinRT types:
/// <c>WindowsBluetoothSource</c> in the app, a fake in the tests (which drive the provider's
/// scheduling, debounce, coalescing and watcher restarts with it).
/// </summary>
internal interface IBluetoothSource
{
    /// <summary>A new, not yet started watcher over the paired Classic and LE association endpoints.</summary>
    IBluetoothEndpointWatcher CreateEndpointWatcher();

    /// <summary>
    /// DEVPKEY_Bluetooth_Battery of the first node in the container that has it, unclamped; null when none
    /// has it or the read failed (logged).
    /// </summary>
    Task<int?> ReadPnpBatteryAsync(Guid containerId);

    /// <summary>
    /// Starts watching the PnP battery property of one container; <paramref name="onChanged"/> is called (on
    /// a background thread) when it changes. Dispose to stop. Throws when the watch can't be created.
    /// </summary>
    IDisposable WatchPnpBattery(Guid containerId, Action onChanged);

    /// <summary>
    /// Reads the GATT Battery Level once and subscribes to its notifications. Subscription is null when the
    /// device has no readable Battery Service or no notifications; Level may then still hold a one-time read.
    /// </summary>
    Task<(IGattBatterySubscription? Subscription, int? Level)> SubscribeGattBatteryAsync(string endpointId, Action onChanged);

    /// <summary>One GATT Battery Level read, unclamped; null when it can't be read (logged).</summary>
    Task<int?> ReadGattBatteryAsync(string endpointId);

    /// <summary>
    /// Kind from the LE appearance or the Classic class of device; <see cref="DeviceKind.Unknown"/> when the
    /// device is gone or tells nothing. Throws when the device can't be opened (often transient).
    /// </summary>
    Task<DeviceKind> ClassifyAsync(BluetoothEndpoint endpoint);
}

/// <summary>GATT Battery Level notifications of one LE device.</summary>
internal interface IGattBatterySubscription : IDisposable
{
    /// <summary>Latest battery level in percent; null until the device sent or answered one.</summary>
    int? Level { get; }
}

/// <summary>
/// The association-endpoint watcher (a <c>DeviceWatcher</c> in the app). Events come on background threads,
/// in the order Windows reports them: Added for every endpoint, EnumerationCompleted once, then live changes.
/// </summary>
internal interface IBluetoothEndpointWatcher
{
    /// <summary>An endpoint was found: id, name and the requested AEP properties.</summary>
    event Action<string, string, IReadOnlyDictionary<string, object>>? Added;

    /// <summary>Properties of a known endpoint changed (only the changed ones are in the dictionary).</summary>
    event Action<string, IReadOnlyDictionary<string, object>>? Updated;

    event Action<string>? Removed;

    /// <summary>The initial enumeration is done; changes after this are live.</summary>
    event Action? EnumerationCompleted;

    /// <summary>The watcher stopped; true when Windows aborted it (it then delivers nothing any more).</summary>
    event Action<bool>? Stopped;

    /// <summary>Starts it; may throw (the provider then retries like after an abort).</summary>
    void Start();

    /// <summary>Stops it if it is running.</summary>
    void Stop();
}
