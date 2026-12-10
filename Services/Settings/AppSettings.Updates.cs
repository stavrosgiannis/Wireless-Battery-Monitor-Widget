using System.Globalization;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>
/// The update check: the user's switch, plus what the last check found (kept across restarts so the
/// settings show the last check and each new version's notification appears only once).
/// </summary>
public sealed partial class AppSettings
{
    // State of the update check, not a user setting: not reported by Changed, kept by ResetToDefaults.
    private const string UpdateLastCheckKey = "Updates.LastCheckUtc";
    private const string UpdateLatestKey = "Updates.LatestVersion";
    private const string UpdateNotifiedKey = "Updates.NotifiedVersion";

    /// <summary>Ask GitHub at the start of the app whether a newer release exists (default on).</summary>
    public bool CheckForUpdates
    {
        get => GetBool(Keys.CheckForUpdates, true);
        set => SetBool(Keys.CheckForUpdates, value, true);
    }

    /// <summary>When the last check got an answer from GitHub; null if it never did.</summary>
    public DateTimeOffset? UpdateLastCheck
    {
        get => store.TryGet<string>(UpdateLastCheckKey, out var text)
               && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
            ? time
            : null;
        set
        {
            if (value is { } time) store.Set(UpdateLastCheckKey, time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            else store.Remove(UpdateLastCheckKey);
        }
    }

    /// <summary>The latest release the last successful check found.</summary>
    public ReleaseVersion? UpdateLatestVersion
    {
        get => GetVersion(UpdateLatestKey);
        set => SetVersion(UpdateLatestKey, value);
    }

    /// <summary>The newest version a notification was already shown (or the hint already seen) for.</summary>
    public ReleaseVersion? UpdateNotifiedVersion
    {
        get => GetVersion(UpdateNotifiedKey);
        set => SetVersion(UpdateNotifiedKey, value);
    }

    private ReleaseVersion? GetVersion(string key) =>
        store.TryGet<string>(key, out var text) && ReleaseVersion.TryParse(text, out var version) ? version : null;

    private void SetVersion(string key, ReleaseVersion? value)
    {
        if (value is { } version) store.Set(key, version.ToString());
        else store.Remove(key);
    }
}
