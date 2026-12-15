using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Runs the update check: once right at the start of the app (when the switch is on), and when the
/// user presses <c>UpdateCheckNowButton</c>, and, when the user asks for it (<c>UpdateInstallButton</c>), the
/// download of the new version (<see cref="InstallAsync"/>). Nothing is ever installed without that click. Used on the UI
/// thread: the settings are read and written there (the awaited request continues on it).
/// </summary>
public sealed class UpdateService
{
    private readonly UpdateChecker _checker;
    private readonly AppSettings _settings;
    private readonly TimeProvider _time;
    private readonly UpdateInstaller? _installer;
    private Task<UpdateCheckResult>? _running;
    private Task<UpdatePrepareResult>? _installing;
    private bool _isChecking;

    /// <param name="currentVersion">The running app's version text (e.g. "1.2.3-dev.4").</param>
    /// <param name="installer">Downloads and checks a new version; null where the app cannot update itself.</param>
    public UpdateService(UpdateChecker checker, AppSettings settings, string currentVersion, TimeProvider time,
        UpdateInstaller? installer = null)
    {
        _checker = checker;
        _settings = settings;
        _time = time;
        _installer = installer;
        Current = ReleaseVersion.TryParse(currentVersion, out var version) ? version : default;
    }

    /// <summary>
    /// The check at the start found a release that is newer than the app and newer than any release found
    /// before: show the notification. Raised once per version, never for <c>UpdateCheckNowButton</c>.
    /// </summary>
    public event EventHandler<ReleaseVersion>? UpdateFound;

    /// <summary>A check started or ended (<see cref="IsChecking"/>, <see cref="AvailableVersion"/>, …).</summary>
    public event EventHandler? StateChanged;

    /// <summary>The running version; 0.0.0 for a build without a version tag.</summary>
    public ReleaseVersion Current { get; }

    /// <summary>False for a build without a version tag: there is nothing to compare with.</summary>
    public bool CanCheck => !Current.IsUnknown;

    /// <summary>A newer release than the running app, as found by the last successful check.</summary>
    public ReleaseVersion? AvailableVersion =>
        CanCheck && _settings.UpdateLatestVersion is { } latest && latest > Current ? latest : null;

    /// <summary>When GitHub last answered a check.</summary>
    public DateTimeOffset? LastCheck => _settings.UpdateLastCheck;

    public bool IsChecking => _isChecking;

    /// <summary><c>UpdateInstallButton</c> is offered: a newer version is known and this app can replace itself.</summary>
    public bool CanInstall => _installer is not null && AvailableVersion is not null;

    /// <summary>True while the new version is downloaded and checked.</summary>
    public bool IsInstalling => _installing is { IsCompleted: false };

    /// <summary>Download progress 0…1 while <see cref="IsInstalling"/>; null when the size is not known yet.</summary>
    public double? InstallProgress { get; private set; }

    /// <summary>Why the last <c>UpdateInstallButton</c> press failed; null after a success or before the first.</summary>
    public UpdateInstallError? LastInstallError { get; private set; }

    /// <summary>
    /// The new version is downloaded and checked: the app starts it (the portable helper, or App Installer
    /// for the .msix) and, for the portable app, quits.
    /// </summary>
    public event EventHandler<PreparedUpdate>? UpdateReady;

    /// <summary><c>UpdateInstallButton</c> failed (<see cref="LastInstallError"/>); nothing was changed.</summary>
    public event EventHandler<UpdateInstallError>? InstallFailed;

    /// <summary>How the last check of this session ended; null before the first.</summary>
    public UpdateCheckStatus? LastStatus { get; private set; }

    /// <summary>The check at the start of the app; nothing when the switch is off or the build has no version.</summary>
    public Task StartAsync() =>
        _settings.CheckForUpdates && CanCheck ? RunAsync(manual: false) : Task.CompletedTask;

    /// <summary><c>UpdateCheckNowButton</c>: checks at once, also with the automatic check switched off.</summary>
    public Task<UpdateCheckResult> CheckNowAsync() => RunAsync(manual: true);

    private Task<UpdateCheckResult> RunAsync(bool manual)
    {
        if (_isChecking && _running is not null) return _running;
        _running = RunCoreAsync(manual);
        return _running;
    }

    private async Task<UpdateCheckResult> RunCoreAsync(bool manual)
    {
        _isChecking = true;
        StateChanged?.Invoke(this, EventArgs.Empty);
        UpdateCheckResult result;
        try
        {
            result = await _checker.CheckAsync(Current);
        }
        catch (Exception ex)
        {
            UpdateLog.Fail($"Check failed: {ex.Message}");
            result = new UpdateCheckResult(UpdateCheckStatus.Failed);
        }

        ReleaseVersion? found = null;
        if (result.Latest is { } latest)
        {
            _settings.UpdateLastCheck = _time.GetUtcNow();
            _settings.UpdateLatestVersion = latest;
            if (result.Status == UpdateCheckStatus.UpdateAvailable
                && (_settings.UpdateNotifiedVersion is not { } notified || latest > notified))
            {
                _settings.UpdateNotifiedVersion = latest;
                if (!manual) found = latest;
            }
        }

        LastStatus = result.Status;
        _isChecking = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (found is { } version) UpdateFound?.Invoke(this, version);
        return result;
    }

    /// <summary>
    /// <c>UpdateInstallButton</c>: downloads the newer version found by the last check and raises
    /// <see cref="UpdateReady"/> or <see cref="InstallFailed"/>. A second call while it runs joins the first.
    /// </summary>
    public Task<UpdatePrepareResult> InstallAsync()
    {
        if (_installing is { IsCompleted: false }) return _installing;
        if (_installer is null || AvailableVersion is not { } version)
            return Task.FromResult(new UpdatePrepareResult(null, UpdateInstallError.NoPackage));
        _installing = InstallCoreAsync(_installer, version);
        return _installing;
    }

    private async Task<UpdatePrepareResult> InstallCoreAsync(UpdateInstaller installer, ReleaseVersion version)
    {
        InstallProgress = null;
        LastInstallError = null;
        StateChanged?.Invoke(this, EventArgs.Empty);

        var progress = new Progress<double>(value =>
        {
            // Every whole percent is enough for the panel.
            if (InstallProgress is { } last && Math.Floor(value * 100) == Math.Floor(last * 100)) return;
            InstallProgress = value;
            if (IsInstalling) StateChanged?.Invoke(this, EventArgs.Empty);
        });

        UpdatePrepareResult result;
        try
        {
            result = await installer.PrepareAsync(version, progress);
        }
        catch (Exception ex)
        {
            // The installer maps every failure it expects (network, checksum, folder, package) itself; what gets
            // here is unexpected and could have happened in any step. "Try again later" is the safest advice.
            UpdateLog.Fail($"Install failed: {ex}");
            result = new UpdatePrepareResult(null, UpdateInstallError.DownloadFailed);
        }

        LastInstallError = result.Error;
        InstallProgress = null;
        // _installing still names this task: mark it done before the events, so the panel shows the end state.
        _installing = Task.FromResult(result);
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (result.Prepared is { } prepared) UpdateReady?.Invoke(this, prepared);
        else if (result.Error is { } error) InstallFailed?.Invoke(this, error);
        return result;
    }

    /// <summary>
    /// Removes what an update left behind once the new version runs: for the portable app the download and
    /// the old files in the app folder, for MSIX the downloaded .msix in the temp folder. False when it has to be tried again later (the helper may still be running).
    /// </summary>
    public bool CleanUpAfterUpdate() => IsInstalling || _installer is null || _installer.CleanUp();

    /// <summary>An earlier update left files behind (portable folders, or the downloaded .msix).</summary>
    public bool HasUpdateLeftovers => _installer?.HasLeftovers ?? false;
}
