using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services;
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
    /// Runs in the background: the taskbar pill and a tray icon. A click on either opens the app window
    /// (<see cref="FlyoutWindow"/>: devices and settings), above the pill or above the notification area.
    /// </summary>
    public partial class App : Application
    {
        private static readonly TimeSpan ResumeSettleDelay = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ResumeQuietPeriod = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan UpdateCleanUpDelay = TimeSpan.FromSeconds(15);
        private const string InstallUpdateAction = "install-update";

        private readonly ServiceProvider _services;
        private readonly BatteryMonitor _monitor;
        private readonly AppSettings _settings;
        private readonly NotificationService _notifications;
        private BatteryAlerts? _alerts;
        private UpdateService? _updates;
        private DispatcherQueue? _dispatcher;
        private TaskbarWindow? _taskbarWindow;
        private FlyoutWindow? _flyout;
        private TrayIcon? _trayIcon;
        private SystemResumeWatcher? _resumeWatcher;

        public App()
        {
            InitializeComponent();
            UnhandledException += OnUnhandledException;
            _services = new ServiceCollection()
                .AddBatteryProviders()
                .AddAppIdentityServices()
                .AddSingleton<AppSettings>()
                .AddSingleton<NotificationService>()
                .AddSingleton<DeviceReportBuilder>()
                .AddSingleton(_ =>
                {
                    var http = new HttpClient();
                    UpdateChecker.ConfigureClient(http, DeviceReportBuilder.AppVersion);
                    return new UpdateChecker(http);
                })
                .AddSingleton(services =>
                {
                    var http = new HttpClient();
                    UpdateInstaller.ConfigureDownloadClient(http, DeviceReportBuilder.AppVersion);
                    string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Wireless Battery Monitor Widget.exe");
                    return new UpdateInstaller(
                        services.GetRequiredService<UpdateChecker>(),
                        http,
                        AppIdentity.IsPackaged ? UpdatePackageKind.Msix : UpdatePackageKind.Portable,
                        Path.GetDirectoryName(exePath)!,
                        Path.GetFileName(exePath),
                        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
                })
                .BuildServiceProvider();
            _monitor = _services.GetRequiredService<BatteryMonitor>();
            _settings = _services.GetRequiredService<AppSettings>();
            _notifications = _services.GetRequiredService<NotificationService>();
            // Before any window loads its strings.
            LanguageService.Apply(_settings.Language);
            // Keep running without any open window; "Beenden" in the tray menu ends the app.
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        }

        /// <summary>
        /// Builds the windows, the tray icon and the services. <c>async void</c> (the override): an exception here
        /// used to end the process without a trace in Release builds, so it is caught and logged.
        /// </summary>
        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                _dispatcher = DispatcherQueue.GetForCurrentThread();
                _notifications.Register();
                _notifications.Invoked += (_, _) => _dispatcher.TryEnqueue(ShowFlyout);
                _notifications.ActionInvoked += (_, action) =>
                {
                    if (action == InstallUpdateAction) _dispatcher.TryEnqueue(InstallUpdate);
                };
                _alerts = new BatteryAlerts(_monitor, _settings, _notifications, _dispatcher);
                _updates = new UpdateService(
                    _services.GetRequiredService<UpdateChecker>(),
                    _settings,
                    DeviceReportBuilder.AppVersion,
                    TimeProvider.System,
                    _services.GetRequiredService<UpdateInstaller>());
                _updates.UpdateFound += (_, version) => ShowUpdateNotification(version);
                _updates.UpdateReady += (_, prepared) => StartPreparedUpdate(prepared);
                _updates.InstallFailed += (_, error) => ShowUpdateFailed(error);

                _monitor.DevicesChanged += OnDevicesChanged;
                _monitor.Start();

                _taskbarWindow = new TaskbarWindow(
                    _monitor,
                    _settings,
                    pillBounds => GetFlyout().Toggle(pillBounds),
                    () => _alerts.IsQuiet);
                _taskbarWindow.NoRoomChanged += (_, hasNoRoom) => { if (hasNoRoom) _alerts.WarnNoRoom(); };
                try
                {
                    _trayIcon = new TrayIcon(
                        Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"),
                        Strings.Get("AppDisplayName"),
                        BuildTrayMenu,
                        ToggleFlyout);
                }
                catch (InvalidOperationException ex)
                {
                    // Without a tray icon the flyout is still reachable from the pill and a second start.
                    AppLog.Warn("App", $"Tray icon unavailable: {ex.Message}");
                }

                // Device states can change unseen while the PC sleeps or the session is locked.
                _resumeWatcher = new SystemResumeWatcher(OnSystemResumed);
                // Nobody sees the pill while locked or with the display off: it pauses its timers and animations.
                _resumeWatcher.ActivityChanged += (_, activity) => _taskbarWindow?.SetSystemActivity(activity);

                // A second start of the app is redirected here (see Program.Main).
                SingleInstance.OnRedirected(() => _dispatcher.TryEnqueue(ShowFlyout));

                // One check right at the start (when switched on); the window and pill don't wait for it.
                _ = _updates.StartAsync();
                AfterUpdate();

                await _settings.LoadAutostartAsync();
            }
            catch (Exception ex)
            {
                AppLog.Error("App", $"Start failed: {ex}");
                // Without the pill there is nothing on screen to reach the app by (not even "Beenden" in the tray
                // menu, which comes later): end it instead of leaving an invisible process. A failure after that
                // point (e.g. reading the autostart state) keeps the app running.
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

        /// <summary>The check at the start found a new release (once per version); the master switch applies.</summary>
        private void ShowUpdateNotification(ReleaseVersion version)
        {
            if (!_settings.NotificationsEnabled || _updates is null) return;
            if (_updates.CanInstall)
            {
                _notifications.ShowWithAction(
                    Strings.Format("ToastUpdateTitle", version),
                    Strings.Format("ToastUpdateInstallText", _updates.Current),
                    (Strings.Get("ToastUpdateInstallButton"), InstallUpdateAction),
                    (Strings.Get("ToastUpdateNotesButton"), UpdateChecker.ReleasePage(version)));
                return;
            }
            _notifications.Show(
                Strings.Format("ToastUpdateTitle", version),
                Strings.Format("ToastUpdateText", _updates.Current),
                (Strings.Get("ToastUpdateButton"), UpdateChecker.ReleasePage(version)));
        }

        /// <summary>"Jetzt installieren" (notification, tray, settings): download and check; see <see cref="StartPreparedUpdate"/>.</summary>
        private void InstallUpdate()
        {
            if (_updates is null || !_updates.CanInstall) return;
            _ = _updates.InstallAsync(); // never throws; ends in UpdateReady or InstallFailed
        }

        /// <summary>
        /// The new version is downloaded and checked. Portable: start its helper, which waits for this
        /// process to end, replaces the files and starts the new version; so quit. MSIX: open the package in
        /// App Installer, which updates the app (settings stay, Windows keeps them across package updates).
        /// </summary>
        private void StartPreparedUpdate(PreparedUpdate prepared)
        {
            try
            {
                if (prepared.Kind == UpdatePackageKind.Msix)
                {
                    Process.Start(new ProcessStartInfo(prepared.FilePath) { UseShellExecute = true })?.Dispose();
                    return;
                }

                var installer = _services.GetRequiredService<UpdateInstaller>();
                var portable = installer.Portable!;
                var info = new ProcessStartInfo(prepared.FilePath)
                {
                    UseShellExecute = false,
                    WorkingDirectory = portable.StagedAppDir,
                };
                foreach (string argument in UpdateHelper.BuildArguments(new UpdateHelper.Request(
                             Environment.ProcessId, portable.AppDir, Path.GetFileName(prepared.FilePath))))
                    info.ArgumentList.Add(argument);
                using var helper = Process.Start(info) ?? throw new InvalidOperationException("The update helper did not start.");
                UpdateLog.Write($"Update to {prepared.Version} handed to the helper (pid {helper.Id}); quitting.");
                Quit();
            }
            catch (Exception ex)
            {
                UpdateLog.Fail($"Starting the update to {prepared.Version} failed: {ex.Message}");
                ShowUpdateFailed(UpdateInstallError.InvalidPackage);
            }
        }

        private void ShowUpdateFailed(UpdateInstallError error)
        {
            if (_updates?.AvailableVersion is not { } version) return;
            _notifications.Show(
                Strings.Get("ToastUpdateFailedTitle"),
                UpdateErrorText(error),
                (Strings.Get("ToastUpdateButton"), UpdateChecker.ReleasePage(version)));
        }

        /// <summary>The reason shown when "Jetzt installieren" failed (notification and settings).</summary>
        public static string UpdateErrorText(UpdateInstallError error) => Strings.Get(error switch
        {
            UpdateInstallError.NoPackage => "UpdateErrorNoPackage",
            UpdateInstallError.ChecksumMismatch => "UpdateErrorChecksum",
            UpdateInstallError.FolderNotWritable => "UpdateErrorFolder",
            UpdateInstallError.InvalidPackage => "UpdateErrorPackage",
            _ => "UpdateErrorDownload",
        });

        /// <summary>
        /// Started by the update helper: tell it this version runs (or, after a failed update, say so), and
        /// remove what the update left in the app folder once the helper has ended.
        /// </summary>
        private async void AfterUpdate()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var portable = _services.GetRequiredService<UpdateInstaller>().Portable;
                if (args.Contains(UpdateHelper.UpdatedArgument))
                {
                    portable?.MarkStarted();
                    UpdateLog.Write($"Started as {DeviceReportBuilder.AppVersion} after an update.");
                }
                else if (args.Contains(UpdateHelper.FailedArgument) && _settings.NotificationsEnabled)
                {
                    _notifications.Show(Strings.Get("ToastUpdateFailedTitle"), Strings.Get("ToastUpdateRestoredText"));
                }

                if (_updates is null || !_updates.HasUpdateLeftovers) return;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    await Task.Delay(UpdateCleanUpDelay);
                    if (_updates is null || _updates.CleanUpAfterUpdate()) return;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("App", $"After-update steps failed: {ex.Message}");
            }
        }

        private void OpenReleasePage(ReleaseVersion version) =>
            _ = Windows.System.Launcher.LaunchUriAsync(UpdateChecker.ReleasePage(version));

        private TrayMenuItem[] BuildTrayMenu()
        {
            List<TrayMenuItem> items =
            [
                new(Strings.Get("TrayOpenWindow"), ShowFlyout, IsDefault: true),
                new(Strings.Get("RefreshNow"), () => _ = _monitor.RefreshNowAsync()),
                new(Strings.Get("TrayStartWithWindows"), ToggleAutostart, IsChecked: _settings.StartWithWindows),
                new(Strings.Get("TrayResetPosition"), () => _taskbarWindow?.ResetPosition()),
            ];
            if (_updates?.AvailableVersion is { } update)
            {
                if (_updates.IsInstalling)
                    items.Add(new(Strings.Format("TrayUpdateInstalling", update)));
                else if (_updates.CanInstall)
                    items.Add(new(Strings.Format("TrayUpdateInstall", update), InstallUpdate));
                else
                    items.Add(new(Strings.Format("TrayUpdateAvailable", update), () => OpenReleasePage(update)));
            }
            items.Add(TrayMenuItem.Separator);
            items.Add(new(Strings.Get("TrayQuit"), Quit));
            return [.. items];
        }

        /// <summary>Tray icon click: opens the window above the tray, or closes it when it is open.</summary>
        private void ToggleFlyout() => GetFlyout().Toggle();

        private void ShowFlyout()
        {
            var flyout = GetFlyout();
            if (!flyout.IsOpen) flyout.Show();
        }

        private FlyoutWindow GetFlyout() => _flyout ??= new FlyoutWindow(
            _monitor,
            new GeneralViewServices(
                _settings, _alerts!, _notifications, _services.GetRequiredService<DeviceReportBuilder>(), _updates!, Restart),
            new AppearanceViewServices(_settings, () => _taskbarWindow?.PreviewConnectionEffect()));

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

        private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
            _dispatcher?.TryEnqueue(() => _trayIcon?.SetToolTip(BuildToolTip(devices)));

        private static string BuildToolTip(IReadOnlyList<WirelessDevice> devices)
        {
            var lines = devices
                .Where(d => d.Battery is not null)
                .Select(d => $"{d.Name}: {d.Battery!.Percent} %{(d.Battery.IsCharging == true ? " " + Strings.Get("TrayToolTipCharging") : "")}")
                .ToList();
            return lines.Count == 0
                ? $"{Strings.Get("AppDisplayName")}\n{Strings.Get("TrayToolTipNone")}"
                : string.Join("\n", lines);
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
            _monitor.DevicesChanged -= OnDevicesChanged;
            _alerts?.Dispose();
            _resumeWatcher?.Dispose();
            _trayIcon?.Dispose();
            _flyout?.Close();
            _taskbarWindow?.Close();
            _services.Dispose(); // disposes the monitor, every provider and the notification service
        }
    }
}
