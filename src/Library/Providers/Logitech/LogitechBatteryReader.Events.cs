using System.Diagnostics.CodeAnalysis;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using static Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechBatteryDecoder;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Event side of the reader:
/// <list type="bullet">
/// <item>HID arrival / removal of a receiver or a cable-connected device → debounced full read
/// (that read also opens or closes the listeners below);</item>
/// <item>receiver link notifications (HID++ 1.0 0x41: device switched on / off, or switched to cable mode)
/// → debounced full read; a device whose link went down is hidden until it answers again;</item>
/// <item>battery broadcasts (event 0 of 0x1004 / 0x1000 / 0x1001, same payload as the status reply)
/// → the device is updated directly, without any request.</item>
/// </list>
/// </summary>
// The listeners and the HID watcher live from StartWatching to StopWatching (the provider stops the watch
// when it is disposed), not for the reader's lifetime: the reader itself owns nothing to dispose.
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Owned by the watch, released by StopWatching")]
internal sealed partial class LogitechBatteryReader
{
    internal static readonly TimeSpan HidChangeDelay = TimeSpan.FromMilliseconds(500);
    internal static readonly TimeSpan LinkUpDelay = TimeSpan.FromMilliseconds(1000); // device needs a moment to answer
    internal static readonly TimeSpan LinkDownDelay = TimeSpan.FromMilliseconds(300);

    private readonly Lock _watchGate = new();
    private IDisposable? _hidWatcher;
    private HidppListeners? _listeners;

    public TimeSpan SafetyPollInterval { get; } = TimeSpan.FromMinutes(5);

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        lock (_watchGate)
        {
            if (_hidWatcher is not null) return;
            _listeners = new HidppListeners(_transport, OnNotification, path => Raise(new ReaderEvent.RefreshRequested(
                $"HID++ endpoint lost {HidPath.ProductId(path):X4}", HidChangeDelay)));
            _hidWatcher = _transport.WatchArrivals([LogitechDevices.LongReports, LogitechDevices.BleReports],
                change => Raise(new ReaderEvent.RefreshRequested(
                    $"HID {(change.Arrived ? "arrival" : "removal")} {HidPath.ProductId(change.Path):X4}", HidChangeDelay)));
        }
    }

    public void StopWatching()
    {
        lock (_watchGate)
        {
            _hidWatcher?.Dispose();
            _hidWatcher = null;
            _listeners?.Dispose();
            _listeners = null;
        }
    }

    /// <summary>Follows the endpoints found by the latest read: listen on new ones, release removed ones.</summary>
    private void SyncListeners(IReadOnlyDictionary<string, string?> endpoints)
    {
        lock (_watchGate) _listeners?.Sync(endpoints);
    }

    private void OnNotification(string longPath, HidppNotification notification)
    {
        switch (notification)
        {
            case HidppNotification.LinkChanged link:
                if (!link.IsConnected) _endpoints.MarkLinkDown(longPath, link.DeviceIndex);
                Raise(new ReaderEvent.RefreshRequested(
                    $"HID++ link {(link.IsConnected ? "up" : "down")}, slot {link.DeviceIndex}",
                    link.IsConnected ? LinkUpDelay : LinkDownDelay));
                break;

            case HidppNotification.FeatureEvent { EventId: 0 } e
                when _endpoints.TryGetKnown(HidppEndpointReader.DeviceKey(longPath, e.DeviceIndex), out var known)
                     && known.FeatureIndex == e.FeatureIndex:
                if (Decode(known.FeatureId, e.Parameters, known.LastReading) is not { } reading) return;
                known.LastReading = reading;
                if (_hiddenDuplicates.Contains(known.Key)) return; // shown as its cable entry instead
                Raise(new ReaderEvent.DeviceUpdated(
                    $"HID++ battery event {known.Name}: {reading.Percent} %, charging={reading.IsCharging}",
                    known.Key, device => device with { Battery = reading }));
                break;
        }
    }

    private void Raise(ReaderEvent e) => Changed?.Invoke(this, e);
}
