using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>What the tray menu and a click on the tray icon do that belongs to the app (its windows, quitting).</summary>
/// <param name="ShowWindow">"Fenster öffnen": opens the app window when it is not open.</param>
/// <param name="ToggleWindow">A click on the icon: opens the window above the tray, or closes it.</param>
/// <param name="ResetPosition">"Position zurücksetzen" of the pill.</param>
/// <param name="Quit">"Beenden".</param>
internal sealed record TrayActions(Action ShowWindow, Action ToggleWindow, Action ResetPosition, Action Quit);

/// <summary>
/// The tray icon: its menu (built when it opens, so it shows the current autostart and update state) and its
/// tooltip (<see cref="TrayToolTip"/>, updated on every device change). Runs on the UI thread. Created before
/// the monitor starts, so no device change is missed; the icon itself appears with <see cref="Show"/>.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private readonly BatteryMonitor _monitor;
    private readonly AppSettings _settings;
    private readonly UpdateService _updates;
    private readonly UpdateCoordinator _updateCoordinator;
    private readonly DispatcherQueue _dispatcher;
    private readonly TrayActions _actions;
    private TrayIcon? _icon;

    public TrayController(BatteryMonitor monitor, AppSettings settings, UpdateService updates,
        UpdateCoordinator updateCoordinator, DispatcherQueue dispatcher, TrayActions actions)
    {
        _monitor = monitor;
        _settings = settings;
        _updates = updates;
        _updateCoordinator = updateCoordinator;
        _dispatcher = dispatcher;
        _actions = actions;
        _monitor.DevicesChanged += OnDevicesChanged;
    }

    /// <summary>Adds the icon to the notification area; without it the app stays reachable from the pill.</summary>
    public void Show()
    {
        try
        {
            _icon = new TrayIcon(
                Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"),
                Strings.Get("AppDisplayName"),
                BuildMenu,
                _actions.ToggleWindow);
        }
        catch (InvalidOperationException ex)
        {
            // Without a tray icon the flyout is still reachable from the pill and a second start.
            AppLog.Warn("App", $"Tray icon unavailable: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _monitor.DevicesChanged -= OnDevicesChanged;
        _icon?.Dispose();
        _icon = null; // a tooltip update still queued finds no icon
    }

    private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
        _dispatcher.TryEnqueue(() => _icon?.SetToolTip(TrayToolTip.Build(devices, Strings.Get)));

    private TrayMenuItem[] BuildMenu()
    {
        List<TrayMenuItem> items =
        [
            new(Strings.Get("TrayOpenWindow"), _actions.ShowWindow, IsDefault: true),
            new(Strings.Get("RefreshNow"), () => _ = _monitor.RefreshNowAsync()),
            new(Strings.Get("TrayStartWithWindows"), ToggleAutostart, IsChecked: _settings.StartWithWindows),
            new(Strings.Get("TrayResetPosition"), _actions.ResetPosition),
        ];
        if (_updates.AvailableVersion is { } update)
        {
            if (_updates.IsInstalling)
                items.Add(new(Strings.Format("TrayUpdateInstalling", update)));
            else if (_updates.CanInstall)
                items.Add(new(Strings.Format("TrayUpdateInstall", update), _updateCoordinator.InstallUpdate));
            else
                items.Add(new(Strings.Format("TrayUpdateAvailable", update), () => OpenReleasePage(update)));
        }
        items.Add(TrayMenuItem.Separator);
        items.Add(new(Strings.Get("TrayQuit"), _actions.Quit));
        return [.. items];
    }

    private static void OpenReleasePage(ReleaseVersion version) =>
        _ = Windows.System.Launcher.LaunchUriAsync(UpdateChecker.ReleasePage(version));

    private async void ToggleAutostart()
    {
        try
        {
            bool enable = !_settings.StartWithWindows;
            await _settings.SetStartWithWindowsAsync(enable);

            // Disabled by the user in Settings: only they can turn it back on there.
            if (enable && _settings.IsStartWithWindowsBlockedByUser)
                await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("App", $"Autostart toggle failed: {ex.Message}");
        }
    }
}
