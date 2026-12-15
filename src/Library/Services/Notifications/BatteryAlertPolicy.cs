using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Services.Notifications;

/// <summary>What happened to a device that may deserve a notification.</summary>
public enum AlertKind
{
    Connected,
    Disconnected,
    LowBattery,
    FullyCharged,
}

/// <summary>One event for one device; <see cref="Device"/> is the device as last seen.</summary>
public sealed record Alert(AlertKind Kind, WirelessDevice Device);

/// <summary>The events of one device list, plus whether any device came or went (for the connect sounds).</summary>
public sealed record AlertResult(IReadOnlyList<Alert> Alerts, bool AnyConnected, bool AnyDisconnected);

/// <summary>Which notifications the user wants (the switches of <c>SectionNotifications</c>).</summary>
public sealed record AlertSwitches(bool Enabled, bool LowBattery, bool FullyCharged, bool Connection)
{
    public bool Allows(AlertKind kind) => Enabled && kind switch
    {
        AlertKind.LowBattery => LowBattery,
        AlertKind.FullyCharged => FullyCharged,
        AlertKind.Connected or AlertKind.Disconnected => Connection,
        _ => false,
    };
}

/// <summary>
/// The rules behind <c>BatteryAlerts</c> (in the app), without any UI: given each new device list it returns
/// the events that happened, whatever the user's switches say (those are applied by the caller with
/// <see cref="AlertSwitches"/>), so turning a notification on never fires for an old event.
/// <list type="bullet">
/// <item>Low battery: once per device and discharge cycle when the level drops to the threshold or below
/// while not charging; armed again once the level is back at threshold + 5.</item>
/// <item>Fully charged: once when a charging device reports 100 %; armed again below 95 %.</item>
/// <item>Connected / disconnected: not while devices come and go anyway (the first seconds after start
/// and after a resume from sleep, see <see cref="QuietFor"/>).</item>
/// </list>
/// </summary>
public sealed class BatteryAlertPolicy
{
    public const int RearmMargin = 5;
    public const int FullLevel = 100;
    public const int FullRearmLevel = 95;
    public static readonly TimeSpan QuietAfterStart = TimeSpan.FromSeconds(20);

    private readonly TimeProvider _time;
    private readonly Dictionary<string, DeviceAlertState> _states = [];
    private Dictionary<string, WirelessDevice> _connected = [];
    private DateTimeOffset _quietUntil;

    private sealed class DeviceAlertState
    {
        public bool IsLowArmed { get; set; } = true;
        public bool IsFullArmed { get; set; } = true;
    }

    /// <param name="time">The clock; the system clock by default (tests pass a fake).</param>
    public BatteryAlertPolicy(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        QuietFor(QuietAfterStart);
    }

    /// <summary>Devices reconnect after a resume: no connect / disconnect events for a while.</summary>
    public void QuietFor(TimeSpan duration) => _quietUntil = _time.GetUtcNow() + duration;

    /// <summary>Devices are expected to come and go now (after start or resume).</summary>
    public bool IsQuiet => _time.GetUtcNow() < _quietUntil;

    /// <summary>Compares <paramref name="devices"/> with the previous list and returns what happened.</summary>
    /// <param name="lowBatteryThreshold">Percent at or below which a battery counts as low.</param>
    public AlertResult Evaluate(IReadOnlyList<WirelessDevice> devices, int lowBatteryThreshold)
    {
        var alerts = new List<Alert>();
        var current = devices.DistinctBy(d => d.Id).ToDictionary(d => d.Id);
        bool isQuiet = IsQuiet;
        bool anyConnected = false, anyGone = false;
        foreach (var device in current.Values)
        {
            if (!_connected.ContainsKey(device.Id) && !isQuiet)
            {
                anyConnected = true;
                alerts.Add(new Alert(AlertKind.Connected, device));
            }
            CheckBattery(device, lowBatteryThreshold, alerts);
        }
        foreach (var gone in _connected.Values.Where(d => !current.ContainsKey(d.Id)))
        {
            if (!isQuiet)
            {
                anyGone = true;
                alerts.Add(new Alert(AlertKind.Disconnected, gone));
            }
            _states.Remove(gone.Id);
        }
        _connected = current;
        return new AlertResult(alerts, anyConnected, anyGone);
    }

    private void CheckBattery(WirelessDevice device, int threshold, List<Alert> alerts)
    {
        if (device.Battery is not { } battery) return;
        if (!_states.TryGetValue(device.Id, out var state)) _states[device.Id] = state = new DeviceAlertState();

        bool isCharging = battery.IsCharging == true;
        if (state.IsLowArmed && !isCharging && battery.Percent <= threshold)
        {
            state.IsLowArmed = false;
            alerts.Add(new Alert(AlertKind.LowBattery, device));
        }
        else if (battery.Percent >= threshold + RearmMargin)
        {
            state.IsLowArmed = true;
        }

        if (state.IsFullArmed && isCharging && battery.Percent >= FullLevel)
        {
            state.IsFullArmed = false;
            alerts.Add(new Alert(AlertKind.FullyCharged, device));
        }
        else if (battery.Percent < FullRearmLevel)
        {
            state.IsFullArmed = true;
        }
    }
}
