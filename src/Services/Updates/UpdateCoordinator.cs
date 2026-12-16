using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Notifications;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// The self-update workflow around <see cref="UpdateService"/>: the notifications (update found, install failed,
/// restored after a failed update), "Jetzt installieren" from the notification or the pill's menu, handing the
/// prepared update to App Installer or to the portable helper (then <see cref="QuitRequested"/>), and, after an
/// update, telling the helper this version runs and removing what the update left behind. Runs on the UI
/// thread; notification actions arrive on a system thread and are moved onto it. Stays in the app, untested
/// (it starts processes and shows notifications); the parts worth testing live in <see cref="UpdateService"/>,
/// <see cref="UpdateInstaller"/>, <see cref="UpdateHelper"/> and <see cref="UpdateErrorText"/>.
/// </summary>
public sealed class UpdateCoordinator
{
    /// <summary>The action id of the notification's "Jetzt installieren" button.</summary>
    private const string InstallUpdateAction = "install-update";

    /// <summary>The helper may still be running when the new version starts: wait between clean-up attempts.</summary>
    private static readonly TimeSpan CleanUpDelay = TimeSpan.FromSeconds(15);
    private const int CleanUpAttempts = 8;

    private readonly UpdateService _updates;
    private readonly UpdateInstaller _installer;
    private readonly NotificationService _notifications;
    private readonly AppSettings _settings;
    private readonly DispatcherQueue _dispatcher;

    public UpdateCoordinator(UpdateService updates, UpdateInstaller installer, NotificationService notifications,
        AppSettings settings, DispatcherQueue dispatcher)
    {
        _updates = updates;
        _installer = installer;
        _notifications = notifications;
        _settings = settings;
        _dispatcher = dispatcher;
        _notifications.ActionInvoked += (_, action) =>
        {
            if (action == InstallUpdateAction) _dispatcher.TryEnqueue(InstallUpdate);
        };
        _updates.UpdateFound += (_, version) => ShowUpdateNotification(version);
        _updates.UpdateReady += (_, prepared) => StartPreparedUpdate(prepared);
        _updates.InstallFailed += (_, error) => ShowUpdateFailed(error);
    }

    /// <summary>
    /// The portable helper was started and waits for this process to end: the app must quit now. Raised on the
    /// UI thread, synchronously (a failure while quitting is reported as a failed update).
    /// </summary>
    public event EventHandler? QuitRequested;

    /// <summary>
    /// At the start of the app: one update check (when switched on; nothing waits for it), and the steps after
    /// an update (see <see cref="AfterUpdate"/>).
    /// </summary>
    public void Start()
    {
        _ = _updates.StartAsync();
        AfterUpdate();
    }

    /// <summary>"Jetzt installieren" (notification, pill menu): download and check; see <see cref="StartPreparedUpdate"/>.</summary>
    public void InstallUpdate()
    {
        if (!_updates.CanInstall) return;
        _ = _updates.InstallAsync(); // never throws; ends in UpdateReady or InstallFailed
    }

    /// <summary>The check at the start found a new release (once per version); the master switch applies.</summary>
    private void ShowUpdateNotification(ReleaseVersion version)
    {
        if (!_settings.NotificationsEnabled) return;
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

            var portable = _installer.Portable!;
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
            QuitRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            UpdateLog.Fail($"Starting the update to {prepared.Version} failed: {ex.Message}");
            ShowUpdateFailed(UpdateInstallError.InvalidPackage);
        }
    }

    private void ShowUpdateFailed(UpdateInstallError error)
    {
        if (_updates.AvailableVersion is not { } version) return;
        _notifications.Show(
            Strings.Get("ToastUpdateFailedTitle"),
            Strings.Get(UpdateErrorText.ResourceKey(error)),
            (Strings.Get("ToastUpdateButton"), UpdateChecker.ReleasePage(version)));
    }

    /// <summary>
    /// Started by the update helper: tell it this version runs (or, after a failed update, say so), and
    /// remove what the update left in the app folder once the helper has ended.
    /// </summary>
    private async void AfterUpdate()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Contains(UpdateHelper.UpdatedArgument))
            {
                _installer.Portable?.MarkStarted();
                UpdateLog.Write($"Started as {DeviceReportBuilder.AppVersion} after an update.");
            }
            else if (args.Contains(UpdateHelper.FailedArgument) && _settings.NotificationsEnabled)
            {
                _notifications.Show(Strings.Get("ToastUpdateFailedTitle"), Strings.Get("ToastUpdateRestoredText"));
            }

            if (!_updates.HasUpdateLeftovers) return;
            for (int attempt = 0; attempt < CleanUpAttempts; attempt++)
            {
                await Task.Delay(CleanUpDelay);
                if (_updates.CleanUpAfterUpdate()) return;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("App", $"After-update steps failed: {ex.Message}");
        }
    }
}
