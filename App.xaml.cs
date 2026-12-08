using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using StartupTaskState = Windows.ApplicationModel.StartupTaskState;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget
{
    /// <summary>
    /// Runs in the background: the taskbar pill and a tray icon. A click on either opens the compact
    /// device flyout (above the pill, or above the notification area for the tray icon).
    /// </summary>
    public partial class App : Application
    {
        private const string AppName = "Wireless Battery Monitor";
        private static readonly TimeSpan ResumeSettleDelay = TimeSpan.FromSeconds(3);

        private readonly ServiceProvider _services;
        private readonly BatteryMonitor _monitor;
        private DispatcherQueue? _dispatcher;
        private TaskbarWindow? _taskbarWindow;
        private FlyoutWindow? _flyout;
        private TrayIcon? _trayIcon;
        private SystemResumeWatcher? _resumeWatcher;
        private StartupTaskState? _autostartState;

        public App()
        {
            InitializeComponent();
            _services = new ServiceCollection()
                .AddBatteryProviders()
                .AddSingleton<ISettingsStore, LocalSettingsStore>()
                .BuildServiceProvider();
            _monitor = _services.GetRequiredService<BatteryMonitor>();
            // Keep running without any open window; "Beenden" in the tray menu ends the app.
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            _monitor.DevicesChanged += OnDevicesChanged;
            _monitor.Start();

            _taskbarWindow = new TaskbarWindow(
                _monitor,
                new TaskbarPillPositionSettings(_services.GetRequiredService<ISettingsStore>()),
                pillBounds => GetFlyout().Toggle(pillBounds));
            try
            {
                _trayIcon = new TrayIcon(
                    Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"),
                    AppName,
                    BuildTrayMenu,
                    ToggleFlyout);
            }
            catch (InvalidOperationException ex)
            {
                // Without a tray icon the flyout is still reachable from the pill and a second start.
                Debug.WriteLine($"[App] Tray icon unavailable: {ex.Message}");
            }

            // Device states can change unseen while the PC sleeps or the session is locked.
            _resumeWatcher = new SystemResumeWatcher(OnSystemResumed);

            // A second start of the app is redirected here (see Program.Main).
            SingleInstance.OnRedirected(() => _dispatcher.TryEnqueue(ShowFlyout));

            _autostartState = await AutostartService.GetStateAsync();
        }

        private TrayMenuItem[] BuildTrayMenu() =>
        [
            new("Akkustand anzeigen", ShowFlyout, IsDefault: true),
            new("Jetzt aktualisieren", () => _ = _monitor.RefreshNowAsync()),
            new("Mit Windows starten", ToggleAutostart, IsChecked: AutostartService.IsOn(_autostartState)),
            new("Position zurücksetzen", () => _taskbarWindow?.ResetPosition()),
            TrayMenuItem.Separator,
            new("Beenden", Quit),
        ];

        /// <summary>Tray icon click: opens the flyout above the tray, or closes it when it is open.</summary>
        private void ToggleFlyout() => GetFlyout().Toggle();

        private void ShowFlyout()
        {
            var flyout = GetFlyout();
            if (!flyout.IsOpen) flyout.Show();
        }

        private FlyoutWindow GetFlyout() => _flyout ??= new FlyoutWindow(_monitor);

        private async void ToggleAutostart()
        {
            try
            {
                bool enable = !AutostartService.IsOn(_autostartState);
                _autostartState = await AutostartService.SetAsync(enable);

                // Disabled by the user in Settings: only they can turn it back on there.
                if (enable && _autostartState == StartupTaskState.DisabledByUser)
                    await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[App] Autostart toggle failed: {ex.Message}");
            }
        }

        /// <summary>
        /// After a resume, USB devices re-enumerate and Bluetooth reconnects over a few seconds (their own
        /// events follow); the extra refresh catches whatever changed while asleep. Unlock refreshes at once.
        /// </summary>
        private async void OnSystemResumed(string reason)
        {
            Debug.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [App] {reason}: refreshing");
            try
            {
                if (reason == "resume") await Task.Delay(ResumeSettleDelay);
                await _monitor.RefreshNowAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[App] Refresh after {reason} failed: {ex}");
            }
        }

        private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
            _dispatcher?.TryEnqueue(() => _trayIcon?.SetToolTip(BuildToolTip(devices)));

        private static string BuildToolTip(IReadOnlyList<WirelessDevice> devices)
        {
            var lines = devices
                .Where(d => d.Battery is not null)
                .Select(d => $"{d.Name}: {d.Battery!.Percent} %{(d.Battery.IsCharging == true ? " (lädt)" : "")}")
                .ToList();
            return lines.Count == 0
                ? $"{AppName}\nKein Gerät mit Akkustand gefunden"
                : string.Join("\n", lines);
        }

        private void Quit()
        {
            _monitor.DevicesChanged -= OnDevicesChanged;
            _resumeWatcher?.Dispose();
            _trayIcon?.Dispose();
            _flyout?.Close();
            _taskbarWindow?.Close();
            _services.Dispose(); // disposes the monitor and every provider
            Exit();
        }
    }
}
