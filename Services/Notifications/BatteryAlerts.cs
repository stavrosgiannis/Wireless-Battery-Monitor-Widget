using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Services.Notifications;

/// <summary>
/// Decides which notifications the device list deserves, following the user's settings:
/// <list type="bullet">
/// <item>Low battery: once per device and discharge cycle when the level drops to the threshold or below
/// while not charging; armed again once the level is back at threshold + 5.</item>
/// <item>Fully charged: once when a charging device reports 100 %; armed again below 95 %.</item>
/// <item>Connected / disconnected: except while devices come and go anyway (the first seconds after
/// start and after a resume from sleep); also the Windows connect / disconnect sound, if chosen.</item>
/// <item>No room on the taskbar: once per run.</item>
/// </list>
/// The states are tracked even while a notification type is off, so turning it on never fires for an
/// old event. Runs on the UI thread.
/// </summary>
public sealed class BatteryAlerts : IDisposable
{
    private const int RearmMargin = 5;
    private const int FullLevel = 100;
    private const int FullRearmLevel = 95;
    private static readonly TimeSpan QuietAfterStart = TimeSpan.FromSeconds(20);

    private readonly BatteryMonitor _monitor;
    private readonly AppSettings _settings;
    private readonly NotificationService _notifications;
    private readonly DispatcherQueue _dispatcher;
    private readonly Dictionary<string, DeviceAlertState> _states = [];
    private Dictionary<string, WirelessDevice> _connected = [];
    private DateTime _quietUntil;
    private bool _hasWarnedNoRoom;

    private sealed class DeviceAlertState
    {
        public bool IsLowArmed { get; set; } = true;
        public bool IsFullArmed { get; set; } = true;
    }

    public BatteryAlerts(BatteryMonitor monitor, AppSettings settings, NotificationService notifications, DispatcherQueue dispatcher)
    {
        _monitor = monitor;
        _settings = settings;
        _notifications = notifications;
        _dispatcher = dispatcher;
        _quietUntil = DateTime.Now + QuietAfterStart;
        _monitor.DevicesChanged += OnDevicesChanged;
        _settings.Changed += OnSettingChanged;
    }

    /// <summary>Devices reconnect after a resume: no connect / disconnect notifications for a while.</summary>
    public void QuietFor(TimeSpan duration) => _quietUntil = DateTime.Now + duration;

    /// <summary>Devices are expected to come and go now (after start or resume): no alerts, sounds or effects.</summary>
    public bool IsQuiet => DateTime.Now < _quietUntil;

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
        var current = devices.DistinctBy(d => d.Id).ToDictionary(d => d.Id);
        bool isQuiet = IsQuiet;
        bool anyConnected = false, anyGone = false;
        foreach (var device in current.Values)
        {
            if (!_connected.ContainsKey(device.Id) && !isQuiet)
            {
                anyConnected = true;
                Notify(_settings.NotifyConnection, device, "ToastConnectedTitle", "ToastConnectedText");
            }
            CheckBattery(device);
        }
        foreach (var gone in _connected.Values.Where(d => !current.ContainsKey(d.Id)))
        {
            if (!isQuiet)
            {
                anyGone = true;
                Notify(_settings.NotifyConnection, gone, "ToastDisconnectedTitle", "ToastDisconnectedText");
            }
            _states.Remove(gone.Id);
        }
        _connected = current;
        PlayConnectionSound(anyConnected, anyGone);
    }

    /// <summary>One sound per change, however many devices it concerns (connecting wins).</summary>
    private void PlayConnectionSound(bool anyConnected, bool anyGone)
    {
        if (!_settings.ConnectionSound) return;
        if (anyConnected) SystemSounds.DeviceConnected();
        else if (anyGone) SystemSounds.DeviceDisconnected();
    }

    private void CheckBattery(WirelessDevice device)
    {
        if (device.Battery is not { } battery) return;
        if (!_states.TryGetValue(device.Id, out var state)) _states[device.Id] = state = new DeviceAlertState();

        int threshold = _settings.LowBatteryThreshold;
        bool isCharging = battery.IsCharging == true;
        if (state.IsLowArmed && !isCharging && battery.Percent <= threshold)
        {
            state.IsLowArmed = false;
            Notify(_settings.NotifyLowBattery, device, "ToastLowTitle", "ToastLowText");
        }
        else if (battery.Percent >= threshold + RearmMargin)
        {
            state.IsLowArmed = true;
        }

        if (state.IsFullArmed && isCharging && battery.Percent >= FullLevel)
        {
            state.IsFullArmed = false;
            Notify(_settings.NotifyFullyCharged, device, "ToastFullTitle", "ToastFullText");
        }
        else if (battery.Percent < FullRearmLevel)
        {
            state.IsFullArmed = true;
        }
    }

    /// <summary>Title "🖱️ G502 X PLUS: Akku schwach", text "Noch 15 %. …".</summary>
    private void Notify(bool isEnabled, WirelessDevice device, string titleKey, string textKey)
    {
        if (!isEnabled || !_settings.NotificationsEnabled) return;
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
