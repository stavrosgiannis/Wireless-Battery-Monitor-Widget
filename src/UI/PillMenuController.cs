using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>What the pill's context menu does that belongs to the app (its window, quitting).</summary>
/// <param name="ShowWindow">"Fenster öffnen": opens the app window when it is not open.</param>
/// <param name="ResetPosition">"Position zurücksetzen" of the pill.</param>
/// <param name="Quit">"Beenden".</param>
internal sealed record PillMenuActions(Action ShowWindow, Action ResetPosition, Action Quit);

/// <summary>
/// The pill's context menu (right click), which took over the tray icon's menu: built when it opens
/// (<see cref="PillMenu"/>, so it shows the current autostart and update state) and shown as a native menu
/// (<see cref="PopupMenu"/>). Runs on the UI thread.
/// </summary>
internal sealed class PillMenuController : IDisposable
{
    private readonly BatteryMonitor _monitor;
    private readonly AppSettings _settings;
    private readonly UpdateService _updates;
    private readonly UpdateCoordinator _updateCoordinator;
    private readonly PillMenuActions _actions;
    private PopupMenu? _menu;
    private bool _isOpen;

    public PillMenuController(BatteryMonitor monitor, AppSettings settings, UpdateService updates,
        UpdateCoordinator updateCoordinator, PillMenuActions actions)
    {
        _monitor = monitor;
        _settings = settings;
        _updates = updates;
        _updateCoordinator = updateCoordinator;
        _actions = actions;
    }

    /// <summary>Shows the menu at the cursor and runs the chosen entry. A second request while it is open is ignored.</summary>
    public void Show()
    {
        if (_isOpen) return;
        _isOpen = true;
        try
        {
            _menu ??= new PopupMenu();
            var items = PillMenu.Build(new PillMenuState(
                _settings.StartWithWindows, _updates.AvailableVersion, _updates.CanInstall, _updates.IsInstalling), Strings.Get);
            int? chosen = _menu.Show([.. items.Select(i => new PopupMenuItem(i.Text, i.Command is not null, i.IsChecked, i.IsDefault))]);
            if (chosen is int index && items[index].Command is { } command) Run(command);
        }
        catch (Exception ex)
        {
            // The pill's menu is the way to the app's functions: log it, the window stays reachable (second start).
            AppLog.Error("Menu", $"{ex}");
        }
        finally
        {
            _isOpen = false;
        }
    }

    public void Dispose()
    {
        _menu?.Dispose();
        _menu = null;
    }

    private void Run(PillMenuCommand command)
    {
        switch (command)
        {
            case PillMenuCommand.OpenWindow: _actions.ShowWindow(); break;
            case PillMenuCommand.RefreshNow: _ = _monitor.RefreshNowAsync(); break;
            case PillMenuCommand.ToggleAutostart: ToggleAutostart(); break;
            case PillMenuCommand.ResetPosition: _actions.ResetPosition(); break;
            case PillMenuCommand.InstallUpdate: _updateCoordinator.InstallUpdate(); break;
            case PillMenuCommand.OpenReleasePage:
                if (_updates.AvailableVersion is { } version)
                    _ = Windows.System.Launcher.LaunchUriAsync(UpdateChecker.ReleasePage(version));
                break;
            case PillMenuCommand.Quit: _actions.Quit(); break;
        }
    }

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
