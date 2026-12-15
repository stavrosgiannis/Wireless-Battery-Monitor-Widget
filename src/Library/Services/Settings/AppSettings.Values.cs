namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>The simple settings of the <c>TabGeneral</c> tab: one stored key each, with its default.</summary>
public sealed partial class AppSettings
{
    public const int MinLowBatteryThreshold = 5;
    public const int MaxLowBatteryThreshold = 95;
    public const int DefaultLowBatteryThreshold = 20;

    // ---- Widget position ----

    public PillMode PillMode
    {
        get => GetEnum(Keys.PillMode, PillMode.Free);
        set => SetEnum(Keys.PillMode, value, PillMode.Free);
    }

    /// <summary>
    /// Stable id of the monitor whose taskbar holds the pill when no dragged position applies (fixed
    /// mode, or nothing dragged yet); null (default) is the primary monitor.
    /// </summary>
    public string? PillMonitorId
    {
        get => store.TryGet<string>(Keys.PillMonitor, out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;
        set
        {
            string? normalized = string.IsNullOrWhiteSpace(value) ? null : value;
            if (normalized == PillMonitorId) return;
            if (normalized is null) store.Remove(Keys.PillMonitor);
            else store.Set(Keys.PillMonitor, normalized);
            Raise(Keys.PillMonitor);
        }
    }

    /// <summary>Show a notification when the pill finds no free room on the taskbar.</summary>
    public bool WarnWhenNoRoom
    {
        get => GetBool(Keys.WarnWhenNoRoom, true);
        set => SetBool(Keys.WarnWhenNoRoom, value, true);
    }

    // ---- Behavior ----

    /// <summary>Re-assert the pill above the taskbar whenever the shell raises itself (default on).</summary>
    public bool AlwaysOnTop
    {
        get => GetBool(Keys.AlwaysOnTop, true);
        set => SetBool(Keys.AlwaysOnTop, value, true);
    }

    /// <summary>The pill steps aside while the cursor is over it, so the taskbar below can be used.</summary>
    public bool HideOnHover
    {
        get => GetBool(Keys.HideOnHover, false);
        set => SetBool(Keys.HideOnHover, value, false);
    }

    /// <summary>The pill reacts to clicks (opens the window) and drags (default on).</summary>
    public bool PillInteractive
    {
        get => GetBool(Keys.PillInteractive, true);
        set => SetBool(Keys.PillInteractive, value, true);
    }

    // ---- Notifications ----

    /// <summary>Battery level (percent) at or below which a device counts as low.</summary>
    public int LowBatteryThreshold
    {
        get => store.TryGet<int>(Keys.LowBatteryThreshold, out var v) && v is >= MinLowBatteryThreshold and <= MaxLowBatteryThreshold
            ? v
            : DefaultLowBatteryThreshold;
        set
        {
            int clamped = Math.Clamp(value, MinLowBatteryThreshold, MaxLowBatteryThreshold);
            if (clamped == LowBatteryThreshold) return;
            if (clamped == DefaultLowBatteryThreshold) store.Remove(Keys.LowBatteryThreshold);
            else store.Set(Keys.LowBatteryThreshold, clamped);
            Raise(Keys.LowBatteryThreshold);
        }
    }

    /// <summary>Master switch for every Windows notification of the app.</summary>
    public bool NotificationsEnabled
    {
        get => GetBool(Keys.NotificationsEnabled, true);
        set => SetBool(Keys.NotificationsEnabled, value, true);
    }

    public bool NotifyLowBattery
    {
        get => GetBool(Keys.NotifyLowBattery, true);
        set => SetBool(Keys.NotifyLowBattery, value, true);
    }

    public bool NotifyConnection
    {
        get => GetBool(Keys.NotifyConnection, false);
        set => SetBool(Keys.NotifyConnection, value, false);
    }

    public bool NotifyFullyCharged
    {
        get => GetBool(Keys.NotifyFullyCharged, false);
        set => SetBool(Keys.NotifyFullyCharged, value, false);
    }

    /// <summary>The pill segment of a device below the threshold (and not charging) pulses.</summary>
    public bool BlinkWhenLow
    {
        get => GetBool(Keys.BlinkWhenLow, false);
        set => SetBool(Keys.BlinkWhenLow, value, false);
    }

    // ---- System ----

    public AppLanguage Language
    {
        get => GetEnum(Keys.Language, AppLanguage.Automatic);
        set => SetEnum(Keys.Language, value, AppLanguage.Automatic);
    }

    // ---- Helpers: the default is never stored, so a default value reads back the same either way ----

    private bool GetBool(string key, bool fallback) => store.TryGet<bool>(key, out var v) ? v : fallback;

    private void SetBool(string key, bool value, bool fallback)
    {
        if (value == GetBool(key, fallback)) return;
        if (value == fallback) store.Remove(key);
        else store.Set(key, value);
        Raise(key);
    }

    private T GetEnum<T>(string key, T fallback) where T : struct, Enum =>
        store.TryGet<string>(key, out var text) && Enum.TryParse<T>(text, out var v) && Enum.IsDefined(v) ? v : fallback;

    private void SetEnum<T>(string key, T value, T fallback) where T : struct, Enum
    {
        if (EqualityComparer<T>.Default.Equals(value, GetEnum(key, fallback))) return;
        if (EqualityComparer<T>.Default.Equals(value, fallback)) store.Remove(key);
        else store.Set(key, value.ToString());
        Raise(key);
    }
}
