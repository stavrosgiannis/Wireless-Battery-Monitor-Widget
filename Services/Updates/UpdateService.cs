using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Runs the update check: about a minute after the start, then once a day (also across restarts:
/// the time of the last answer is stored), and when the user presses "Jetzt prüfen". It only finds
/// out whether a newer release exists on GitHub; downloading and installing stay with the user.
/// Everything runs on the UI thread: the timer hands its tick to <c>post</c>, and the settings are
/// read and written there.
/// </summary>
public sealed class UpdateService : IDisposable
{
    public static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    public static readonly TimeSpan RetryDelay = TimeSpan.FromHours(1);

    private readonly UpdateChecker _checker;
    private readonly AppSettings _settings;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private ITimer? _timer;
    private Task<UpdateCheckResult>? _running;
    private bool _started;
    private bool _isChecking;

    /// <param name="currentVersion">The running app's version text (e.g. "1.2.3-dev.4").</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public UpdateService(UpdateChecker checker, AppSettings settings, string currentVersion, TimeProvider time, Action<Action> post)
    {
        _checker = checker;
        _settings = settings;
        _time = time;
        _post = post;
        Current = ReleaseVersion.TryParse(currentVersion, out var version) ? version : default;
    }

    /// <summary>
    /// A scheduled check found a release that is newer than the app and newer than any release found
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

    /// <summary>Starts the schedule (and follows the switch in the settings).</summary>
    public void Start()
    {
        if (_started) return;
        _started = true;
        _settings.Changed += OnSettingsChanged;
        Schedule(StartupDelay);
    }

    /// <summary>"Jetzt prüfen": checks at once, also with the automatic check switched off.</summary>
    public Task<UpdateCheckResult> CheckNowAsync() => RunAsync(manual: true);

    private void OnSettingsChanged(object? sender, SettingChangedEventArgs e)
    {
        if (e.Key == AppSettings.Keys.CheckForUpdates) Schedule(StartupDelay);
    }

    /// <summary>
    /// Arms the timer for the next check: a day after the last answer, but not sooner than
    /// <paramref name="minimum"/> from now. Off (or a build without version) disarms it.
    /// </summary>
    private void Schedule(TimeSpan minimum)
    {
        if (!_started || !_settings.CheckForUpdates || !CanCheck)
        {
            _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        TimeSpan due = minimum;
        if (LastCheck is { } last)
        {
            TimeSpan untilDue = last + Interval - _time.GetUtcNow();
            if (untilDue > due) due = untilDue;
        }

        if (_timer is null) _timer = _time.CreateTimer(_ => _post(OnTimer), null, due, Timeout.InfiniteTimeSpan);
        else _timer.Change(due, Timeout.InfiniteTimeSpan);
    }

    private void OnTimer()
    {
        if (_started && _settings.CheckForUpdates) _ = RunAsync(manual: false);
    }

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
        Schedule(result.Status == UpdateCheckStatus.Failed ? RetryDelay : StartupDelay);
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (found is { } version) UpdateFound?.Invoke(this, version);
        return result;
    }

    public void Dispose()
    {
        if (_started) _settings.Changed -= OnSettingsChanged;
        _started = false;
        _timer?.Dispose();
        _timer = null;
    }
}
