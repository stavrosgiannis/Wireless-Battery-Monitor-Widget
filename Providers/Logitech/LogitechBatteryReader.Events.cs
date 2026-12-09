using System.Diagnostics;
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
/// → debounced full read;</item>
/// <item>battery broadcasts (event 0 of 0x1004 / 0x1000 / 0x1001, same payload as the status reply)
/// → the device is updated directly, without any request.</item>
/// </list>
/// </summary>
internal sealed partial class LogitechBatteryReader
{
    private const byte RegisterNotifications = 0x00;
    private const byte WirelessNotificationsFlag = 0x01; // bit 8 of the 24-bit register, i.e. bit 0 of byte 1
    private static readonly TimeSpan HidChangeDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LinkUpDelay = TimeSpan.FromMilliseconds(1000); // device needs a moment to answer
    private static readonly TimeSpan LinkDownDelay = TimeSpan.FromMilliseconds(300);

    private readonly Lock _watchGate = new();
    private HidDeviceWatcher? _hidWatcher;
    private HidppListeners? _listeners;

    public TimeSpan SafetyPollInterval { get; } = TimeSpan.FromMinutes(5);

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        lock (_watchGate)
        {
            if (_hidWatcher is not null) return;
            _listeners = new HidppListeners(OnNotification, path => Raise(new ReaderEvent.RefreshRequested(
                $"HID++ endpoint lost {HidPath.ProductId(path):X4}", HidChangeDelay)));
            _hidWatcher = new HidDeviceWatcher(LogitechDevices.LongReports, LogitechDevices.BleReports);
            _hidWatcher.Changed += (_, change) => Raise(new ReaderEvent.RefreshRequested(
                $"HID {(change.Arrived ? "arrival" : "removal")} {HidPath.ProductId(change.Path):X4}", HidChangeDelay));
            _hidWatcher.Start();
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

    /// <summary>
    /// Receivers only report link changes when "wireless notifications" are on (register 0x00). The flag
    /// is volatile (cleared when the receiver is replugged or the PC sleeps), so it is checked on every read;
    /// only that bit is set, all others are kept. Logitech's own software sets it too.
    /// </summary>
    private async Task EnableReceiverNotificationsAsync(HidppChannel channel, CancellationToken token)
    {
        if (_listeners is null) return; // not watching: nobody would receive them
        var flags = await channel.RegisterAsync(HidppChannel.GetRegister, RegisterNotifications, token).ConfigureAwait(false);
        if (flags is null || (flags[1] & WirelessNotificationsFlag) != 0) return;

        var set = await channel.RegisterAsync(HidppChannel.SetRegister, RegisterNotifications, token,
            flags[0], (byte)(flags[1] | WirelessNotificationsFlag), flags[2]).ConfigureAwait(false);
        Debug.WriteLine($"[Logitech] Wireless notifications {(set is null ? "could not be enabled" : "enabled")} on {channel.Path}");
    }

    private void OnNotification(string longPath, HidppNotification notification)
    {
        switch (notification)
        {
            case HidppNotification.LinkChanged link:
                Raise(new ReaderEvent.RefreshRequested(
                    $"HID++ link {(link.IsConnected ? "up" : "down")}, slot {link.DeviceIndex}",
                    link.IsConnected ? LinkUpDelay : LinkDownDelay));
                break;

            case HidppNotification.FeatureEvent { EventId: 0 } e
                when _known.TryGetValue(DeviceKey(longPath, e.DeviceIndex), out var known)
                     && known.FeatureIndex == e.FeatureIndex:
                if (Decode(known.FeatureId, e.Parameters) is not { } reading) return;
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
