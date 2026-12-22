using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services.Devices;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// What the "Allgemein" tab works with. Notifications come in as the two things the tab needs (whether Windows
/// shows them, and the test notification), not as the services behind them.
/// </summary>
/// <param name="Updates">The update check and download, whose state the "System" panel shows.</param>
/// <param name="DeviceReader">Which devices are supported, and since when: the "Kompatibilität" panel.</param>
/// <param name="DeviceUpdates">"Geräte aktualisieren" there.</param>
/// <param name="NotificationsAvailable">False when Windows refused the notification registration: the tab says so.</param>
/// <param name="ShowTestNotification">"Test senden": sends a sample notification; false if Windows did not show it.</param>
/// <param name="Restart">Restarts the app (after a language change).</param>
public sealed record GeneralViewServices(
    AppSettings Settings, DeviceReportBuilder Reports, UpdateService Updates,
    DeviceReaderHost DeviceReader, DeviceUpdater DeviceUpdates,
    bool NotificationsAvailable, Func<bool> ShowTestNotification, Action Restart);

/// <summary>
/// The "Allgemein" tab: Widget-Position, Verhalten, Benachrichtigungen, System and Kompatibilität
/// (one partial file per panel). Every control writes its setting at once; the controls
/// follow <see cref="AppSettings.Changed"/>, so changes made elsewhere (the pill's menu, dragging the pill,
/// reset) show up live.
/// </summary>
public sealed partial class GeneralView : UserControl
{
    private GeneralViewServices? _services;
    private Dictionary<ToggleSwitch, (Func<bool> Get, Action<bool> Set)> _toggles = [];
    private bool _isLoading; // controls are being set from the settings: no write-back

    public GeneralView()
    {
        InitializeComponent();
    }

    private AppSettings Settings => _services!.Settings;

    public void Initialize(GeneralViewServices services)
    {
        _services = services;
        var s = services.Settings;
        _toggles = new()
        {
            [WarnNoRoomToggle] = (() => s.WarnWhenNoRoom, v => s.WarnWhenNoRoom = v),
            [AlwaysOnTopToggle] = (() => s.AlwaysOnTop, v => s.AlwaysOnTop = v),
            [HideOnHoverToggle] = (() => s.HideOnHover, v => s.HideOnHover = v),
            [InteractiveToggle] = (() => s.PillInteractive, v => s.PillInteractive = v),
            [NotificationsToggle] = (() => s.NotificationsEnabled, v => s.NotificationsEnabled = v),
            [NotifyLowToggle] = (() => s.NotifyLowBattery, v => s.NotifyLowBattery = v),
            [NotifyConnectionToggle] = (() => s.NotifyConnection, v => s.NotifyConnection = v),
            [NotifyFullToggle] = (() => s.NotifyFullyCharged, v => s.NotifyFullyCharged = v),
            [BlinkToggle] = (() => s.BlinkWhenLow, v => s.BlinkWhenLow = v),
            [UpdateCheckToggle] = (() => s.CheckForUpdates, v => s.CheckForUpdates = v),
        };
        FooterText.Text = Strings.Format("GeneralFooter", DeviceReportBuilder.AppVersion);
        NotificationsUnavailableText.Visibility = services.NotificationsAvailable ? Visibility.Collapsed : Visibility.Visible;
        s.Changed += (_, _) => DispatcherQueue.TryEnqueue(Refresh);
        services.Updates.StateChanged += (_, _) => DispatcherQueue.TryEnqueue(RefreshUpdates);
        services.DeviceReader.CurrentChanged += (_, _) => DispatcherQueue.TryEnqueue(RefreshDevices);
        services.DeviceUpdates.StateChanged += (_, _) => DispatcherQueue.TryEnqueue(RefreshDevices);
        Refresh();
    }

    /// <summary>Re-reads every setting into the controls (also the monitor list, which can change any time).</summary>
    public void Refresh()
    {
        if (_services is null) return;
        _isLoading = true;
        try
        {
            foreach (var (toggle, binding) in _toggles) toggle.IsOn = binding.Get();
            NotificationOptions.Opacity = Settings.NotificationsEnabled ? 1 : 0.5;
            NotificationOptions.IsHitTestVisible = Settings.NotificationsEnabled;
            RefreshPosition();
            RefreshThreshold();
            RefreshSystem();
            RefreshUpdates();
            RefreshDevices();
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>Scrolls the tab to "Kompatibilität" (from "Fehlt ein Gerät?").</summary>
    public void BringCompatibilityIntoView() =>
        CompatibilityHeader.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0, AnimationDesired = true });

    private void Toggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading || sender is not ToggleSwitch toggle || !_toggles.TryGetValue(toggle, out var binding)) return;
        binding.Set(toggle.IsOn);
    }
}
