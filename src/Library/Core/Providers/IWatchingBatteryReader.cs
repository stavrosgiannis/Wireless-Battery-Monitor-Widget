using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Core.Providers;

/// <summary>
/// An <see cref="IBatteryReader"/> that also learns about changes by itself: devices plugged in or out,
/// notifications pushed by the hardware. <see cref="ReaderBatteryProvider"/> then re-reads only on such
/// an event and polls just as a safety net, at <see cref="SafetyPollInterval"/>.
/// </summary>
public interface IWatchingBatteryReader : IBatteryReader
{
    /// <summary>Poll interval while watching; catches whatever the events miss.</summary>
    TimeSpan SafetyPollInterval { get; }

    /// <summary>Raised on a background thread. Handlers must not block.</summary>
    event EventHandler<ReaderEvent>? Changed;

    /// <summary>Starts the watchers and listeners. Idle watchers must not cost CPU.</summary>
    void StartWatching();

    /// <summary>Stops and releases every watcher and listener. Safe to call more than once.</summary>
    void StopWatching();

    /// <summary>
    /// The next read must look for devices from scratch: a reader may skip finding devices on polls while its
    /// watchers report no change (manual refresh, resume from sleep). Does nothing by default.
    /// </summary>
    void RescanOnNextRead() { }
}

/// <summary>What a watching reader noticed.</summary>
/// <param name="Reason">Short text for the log, e.g. "HID arrival" or "HID++ battery event".</param>
public abstract record ReaderEvent(string Reason)
{
    /// <summary>Something changed that only a full <see cref="IBatteryReader.ReadAllAsync(CancellationToken)"/> can tell.</summary>
    /// <param name="Delay">Debounce time: further requests within it are merged into one read.</param>
    public sealed record RefreshRequested(string Reason, TimeSpan Delay) : ReaderEvent(Reason);

    /// <summary>The hardware reported new values for one device; no read needed.</summary>
    /// <param name="DeviceId">The <see cref="WirelessDevice.Id"/> to update.</param>
    /// <param name="Update">Returns the device with the new values.</param>
    public sealed record DeviceUpdated(string Reason, string DeviceId, Func<WirelessDevice, WirelessDevice> Update)
        : ReaderEvent(Reason);
}
