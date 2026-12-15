using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Services.Notifications;

/// <summary>
/// Turns device list changes into Windows notifications and sounds, following the user's settings.
/// The rules (low battery, fully charged, connect / disconnect, quiet times) are in
/// <see cref="BatteryAlertPolicy"/>; this class applies the switches, shows the notifications and plays
/// the connect / disconnect sound. Also: "no room on the taskbar", once per run. Runs on the UI thread.
/// </summary>
public sealed class BatteryAlerts : IDisposable
{
    private readonly BatteryMonitor _monitor;
    private readonly AppSettings _settings;
    private readonly NotificationService _notifications;
    private readonly DispatcherQueue _dispatcher;
    private readonly BatteryAlertPolicy _policy = new();
    private bool _hasWarnedNoRoom;

    public BatteryAlerts(BatteryMonitor monitor, AppSettings settings, NotificationService notifications, DispatcherQueue dispatcher)
    {
        _monitor = monitor;
        _settings = settings;
        _notifications = notifications;
        _dispatcher = dispatcher;
        _monitor.DevicesChanged += OnDevicesChanged;
        _settings.Changed += OnSettingChanged;
    }

    /// <summary>Devices reconnect after a resume: no connect / disconnect notifications for a while.</summary>
    public void QuietFor(TimeSpan duration) => _policy.QuietFor(duration);

    /// <summary>Devices are expected to come and go now (after start or resume): no alerts, sounds or effects.</summary>
    public bool IsQuiet => _policy.IsQuiet;

    /// <summary>The pill found no free room on the taskbar (shown once per run, if enabled).</summary>
    public void WarnNoRoom()
    {
        if (_hasWarnedNoRoom || !_settings.NotificationsEnabled || !_settings.WarnWhenNoRoom) return;
        _hasWarnedNoRoom = _notifications.Show(Strings.Get("ToastNoRoomTitle"), Strings.Get("ToastNoRoomText"));
    }

    /// <summary>Sends a sample notification; false if Windows did not show it.</summary>
    public bool ShowTest() =>
        _notifications.Show(Strings.Get("ToastTestTitle"), Strings.Get("ToastTestText"));

    private void OnSettingChanged(object? sender, SettingChangedEventArgs e)
    {
        if (e.Key == AppSettings.Keys.WarnWhenNoRoom && _settings.WarnWhenNoRoom) _hasWarnedNoRoom = false;
    }

    private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
        _dispatcher.TryEnqueue(() => Evaluate(devices));

    private void Evaluate(IReadOnlyList<WirelessDevice> devices)
    {
        var result = _policy.Evaluate(devices, _settings.LowBatteryThreshold);
        var switches = new AlertSwitches(_settings.NotificationsEnabled, _settings.NotifyLowBattery,
            _settings.NotifyFullyCharged, _settings.NotifyConnection);
        foreach (var alert in result.Alerts.Where(a => switches.Allows(a.Kind))) Notify(alert);
        PlayConnectionSound(result.AnyConnected, result.AnyDisconnected);
    }

    /// <summary>One sound per change, however many devices it concerns (connecting wins).</summary>
    private void PlayConnectionSound(bool anyConnected, bool anyGone)
    {
        if (!_settings.ConnectionSound) return;
        if (anyConnected) SystemSounds.DeviceConnected();
        else if (anyGone) SystemSounds.DeviceDisconnected();
    }

    /// <summary>Title <c>ToastLowTitle</c> ("🖱️ G502 X PLUS: battery low"), text <c>ToastLowText</c>.</summary>
    private void Notify(Alert alert)
    {
        (string titleKey, string textKey) = alert.Kind switch
        {
            AlertKind.Connected => ("ToastConnectedTitle", "ToastConnectedText"),
            AlertKind.Disconnected => ("ToastDisconnectedTitle", "ToastDisconnectedText"),
            AlertKind.LowBattery => ("ToastLowTitle", "ToastLowText"),
            _ => ("ToastFullTitle", "ToastFullText"),
        };
        var device = alert.Device;
        int percent = device.Battery?.Percent ?? 0;
        string title = $"{Emoji(device.Kind)} {Strings.Format(titleKey, device.Name)}";
        _notifications.Show(title, Strings.Format(textKey, percent, _settings.LowBatteryThreshold));
    }

    /// <summary>Notifications cannot show our Segoe glyphs; an emoji stands in for the device icon.</summary>
    private static string Emoji(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => "🖱️",
        DeviceKind.Keyboard => "⌨️",
        DeviceKind.Headphones => "🎧",
        DeviceKind.Gamepad => "🎮",
        DeviceKind.Phone => "📱",
        _ => "🔋",
    };

    public void Dispose()
    {
        _monitor.DevicesChanged -= OnDevicesChanged;
        _settings.Changed -= OnSettingChanged;
    }
}
