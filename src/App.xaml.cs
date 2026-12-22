using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services.Devices;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Notifications;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;
using Wireless_Battery_Monitor_Widget.UI.Views;
using Wireless_Battery_Monitor_Widget.UI;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget
{
    /// <summary>
    /// Runs in the background: the taskbar pill, no tray icon. A click on the pill opens the app window
    /// (<see cref="FlyoutWindow"/>: devices and settings) above it; a right click opens its context menu
    /// (<see cref="PillMenuController"/>: window, refresh, autostart, position, update, quit). While the pill is
    /// hidden (no device with a level, a full-screen app), a second start of the app or a notification opens the
    /// window, which can also quit the app.
    /// Builds the container (<see cref="AppRegistration"/>, <see cref="ProviderRegistration"/>,
    /// <see cref="PackagingRegistration"/>), wires the windows, the menu and the update workflow
    /// (<see cref="UpdateCoordinator"/>) together, and owns start, restart and quit.
    /// </summary>
    public partial class App : Application
    {
        private static readonly TimeSpan ResumeSettleDelay = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ResumeQuietPeriod = TimeSpan.FromSeconds(30);

        private readonly ServiceProvider _services;
        private readonly DispatcherQueue _dispatcher;
        private readonly BatteryMonitor _monitor;
        private readonly AppSettings _settings;
        private readonly NotificationService _notifications;
        private BatteryAlerts? _alerts;
        private UpdateService? _updates;
        private TaskbarWindow? _taskbarWindow;
        private FlyoutWindow? _flyout;
        private PillMenuController? _menu;
        private SystemResumeWatcher? _resumeWatcher;

        public App()
        {
            InitializeComponent();
            UnhandledException += OnUnhandledException;
            // Created inside Application.Start's callback (Program.Main), on the UI thread with its queue.
            _dispatcher = DispatcherQueue.GetForCurrentThread();
            _services = new ServiceCollection()
                .AddBatteryProviders()
                .AddAppIdentityServices()
                .AddAppServices(_dispatcher)
                .BuildServiceProvider();
            _monitor = _services.GetRequiredService<BatteryMonitor>();
            _settings = _services.GetRequiredService<AppSettings>();
            _notifications = _services.GetRequiredService<NotificationService>();
            // Before any window loads its strings.
            LanguageService.Apply(_settings.Language);
            // Keep running without any open window; "Beenden" (pill menu or app window) ends the app.
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        }

        /// <summary>
        /// Builds the windows, the pill's menu and the services. <c>async void</c> (the override): an exception here
        /// used to end the process without a trace in Release builds, so it is caught and logged.
        /// </summary>
        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                _notifications.Register();
                _notifications.Invoked += (_, _) => _dispatcher.TryEnqueue(ShowFlyout);
                // After Register and before the monitor starts: the alerts follow DevicesChanged from their
                // constructor, the coordinator the notification and update events.
                _alerts = _services.GetRequiredService<BatteryAlerts>();
                _updates = _services.GetRequiredService<UpdateService>();
                var updateCoordinator = _services.GetRequiredService<UpdateCoordinator>();
                updateCoordinator.QuitRequested += (_, _) => Quit();
                _menu = ActivatorUtilities.CreateInstance<PillMenuController>(_services, new PillMenuActions(
                    ShowFlyoutAtPill, () => _taskbarWindow?.ResetPosition(), () => _dispatcher.TryEnqueue(Quit)));

                _monitor.Start();

                _taskbarWindow = new TaskbarWindow(
                    _monitor,
                    _settings,
                    pillBounds => GetFlyout().Toggle(pillBounds),
                    () => _menu.Show(),
                    () => _alerts.IsQuiet);
                _taskbarWindow.NoRoomChanged += (_, hasNoRoom) => { if (hasNoRoom) _alerts.WarnNoRoom(); };

                // Device states can change unseen while the PC sleeps or the session is locked.
                _resumeWatcher = new SystemResumeWatcher(OnSystemResumed);
                // Nobody sees the pill while locked or with the display off: it pauses its timers and animations.
                _resumeWatcher.ActivityChanged += (_, activity) => _taskbarWindow?.SetSystemActivity(activity);

                // A second start of the app is redirected here (see Program.Main).
                SingleInstance.OnRedirected(() => _dispatcher.TryEnqueue(ShowFlyout));

                // One check right at the start (when switched on); the window and pill don't wait for it.
                updateCoordinator.Start();

                await _settings.LoadAutostartAsync();
            }
            catch (Exception ex)
            {
                AppLog.Error("App", $"Start failed: {ex}");
                // Without the pill there is nothing on screen to reach the app by (its menu has "Beenden"): end
                // it instead of leaving an invisible process. A failure after that point (e.g. reading the
                // autostart state) keeps the app running.
                if (_taskbarWindow is null)
                {
                    ShutDown();
                    Exit();
                }
            }
        }

        /// <summary>
        /// Writes exceptions nobody caught to app.log (<see cref="AppLog"/>), before anything else runs (Program.Main),
        /// so a crash in a Release build leaves a trace. Tasks whose exception was never awaited are marked observed:
        /// they are background work (a refresh, a fire-and-forget update check) whose failure must not end the app.
        /// </summary>
        internal static void LogUnhandledExceptions()
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                AppLog.Error("App", $"Unhandled exception{(e.IsTerminating ? " (terminating)" : "")}: {e.ExceptionObject}");
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                AppLog.Error("App", $"Unobserved task exception: {e.Exception}");
                e.SetObserved();
            };
        }

        /// <summary>
        /// A XAML / dispatcher exception nobody caught: logged, then WinUI ends the app as before (<c>Handled</c> stays
        /// false), because the UI may be in a broken state that a silent "keep going" would hide.
        /// </summary>
        private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e) =>
            AppLog.Error("App", $"Unhandled UI exception: {e.Exception}");

        /// <summary>Opens the window above the notification area (second start, notification).</summary>
        private void ShowFlyout()
        {
            var flyout = GetFlyout();
            if (!flyout.IsOpen) flyout.Show();
        }

        /// <summary>"Fenster öffnen" in the pill's menu: above the pill, like a click on it.</summary>
        private void ShowFlyoutAtPill()
        {
            var flyout = GetFlyout();
            if (!flyout.IsOpen) flyout.Show(_taskbarWindow?.ShownBounds);
        }

        private FlyoutWindow GetFlyout() => _flyout ??= CreateFlyout();

        private FlyoutWindow CreateFlyout()
        {
            var flyout = new FlyoutWindow(
                _monitor,
                new GeneralViewServices(
                    _settings,
                    _services.GetRequiredService<DeviceReportBuilder>(),
                    _updates!,
                    _services.GetRequiredService<DeviceReaderHost>(),
                    _services.GetRequiredService<DeviceUpdater>(),
                    _notifications.IsAvailable,
                    _alerts!.ShowTest,
                    Restart),
                new AppearanceViewServices(_settings, () => _taskbarWindow?.PreviewConnectionEffect()));
            // After the click handler: quitting closes this window.
            flyout.QuitRequested += (_, _) => _dispatcher.TryEnqueue(Quit);
            return flyout;
        }

        /// <summary>
        /// After a resume, USB devices re-enumerate and Bluetooth reconnects over a few seconds (their own
        /// events follow); the extra refresh catches whatever changed while asleep. Unlock refreshes at once.
        /// </summary>
        private async void OnSystemResumed(string reason)
        {
            AppLog.Trace("App", $"{reason}: refreshing");
            try
            {
                // Devices reconnect one by one after sleep: no connect / disconnect notifications for that.
                _alerts?.QuietFor(ResumeQuietPeriod);
                if (reason == "resume") await Task.Delay(ResumeSettleDelay);
                await _monitor.RefreshNowAsync();
            }
            catch (Exception ex)
            {
                AppLog.Error("App", $"Refresh after {reason} failed: {ex}");
            }
        }

        private void Quit()
        {
            ShutDown();
            Exit();
        }

        /// <summary>Restarts the app, e.g. after a language change (strings are loaded when windows are built).</summary>
        private void Restart()
        {
            ShutDown();
            // Starts a new instance once this process has ended (so the single-instance check lets it run).
            var failure = Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
            AppLog.Error("App", $"Restart failed: {failure}");
            Exit();
        }

        private void ShutDown()
        {
            _menu?.Dispose();
            _alerts?.Dispose();
            _resumeWatcher?.Dispose();
            _flyout?.Close();
            _taskbarWindow?.Close();
            _services.Dispose(); // disposes the monitor, every provider and the notification service
        }
    }
}
