using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Runs the update check: once right at the start of the app (when the switch is on), and when the
/// user presses "Jetzt prüfen". It only finds out whether a newer release exists on GitHub;
/// downloading and installing stay with the user. Used on the UI thread: the settings are read and
/// written there (the awaited request continues on it).
/// </summary>
public sealed class UpdateService
{
    private readonly UpdateChecker _checker;
    private readonly AppSettings _settings;
    private readonly TimeProvider _time;
    private Task<UpdateCheckResult>? _running;
    private bool _isChecking;

    /// <param name="currentVersion">The running app's version text (e.g. "1.2.3-dev.4").</param>
    public UpdateService(UpdateChecker checker, AppSettings settings, string currentVersion, TimeProvider time)
    {
        _checker = checker;
        _settings = settings;
        _time = time;
        Current = ReleaseVersion.TryParse(currentVersion, out var version) ? version : default;
    }

    /// <summary>
    /// The check at the start found a release that is newer than the app and newer than any release found
    /// before: show the notification. Raised once per version, never for "Jetzt prüfen".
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

    /// <summary>How the last check of this session ended; null before the first.</summary>
    public UpdateCheckStatus? LastStatus { get; private set; }

    /// <summary>The check at the start of the app; nothing when the switch is off or the build has no version.</summary>
    public Task StartAsync() =>
        _settings.CheckForUpdates && CanCheck ? RunAsync(manual: false) : Task.CompletedTask;

    /// <summary>"Jetzt prüfen": checks at once, also with the automatic check switched off.</summary>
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
            Debug.WriteLine($"[Updates] Check failed: {ex.Message}");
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
}
