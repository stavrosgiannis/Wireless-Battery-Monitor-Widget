using StartupTaskState = Windows.ApplicationModel.StartupTaskState;
using Wireless_Battery_Monitor_Widget.Services.Autostart;
using Wireless_Battery_Monitor_Widget.UI;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>Raised by <see cref="AppSettings.Changed"/>; <see cref="Key"/> is one of <see cref="AppSettings.Keys"/>.</summary>
public sealed class SettingChangedEventArgs(string key) : EventArgs
{
    public string Key { get; } = key;
}

/// <summary>
/// The app's typed user settings on top of <see cref="ISettingsStore"/>. Every value has a default
/// ("not set"); what is read is validated and anything invalid reads as the default.
/// Setters only store and raise <see cref="Changed"/> when the value really changes, so windows can
/// listen and update live without loops. Used on the UI thread; <see cref="Changed"/> is raised there.
/// "Start with Windows" is owned by Windows (MSIX startup task or the Run key, see <see cref="IAutostartService"/>):
/// it is mirrored here so the UI has one place to read and change it, but never stored or reset.
/// </summary>
public sealed partial class AppSettings(ISettingsStore store, IAutostartService autostart)
{
    /// <summary>Keys reported by <see cref="Changed"/>; stored keys follow <c>&lt;Area&gt;.&lt;Name&gt;</c>.</summary>
    public static class Keys
    {
        public const string PillPosition = "TaskbarPill.Position";
        public const string PillMode = "TaskbarPill.Mode";
        public const string PillMonitor = "TaskbarPill.DefaultMonitor";
        public const string WarnWhenNoRoom = "TaskbarPill.WarnWhenNoRoom";
        public const string AlwaysOnTop = "Behavior.AlwaysOnTop";
        public const string HideOnHover = "Behavior.HideOnHover";
        public const string PillInteractive = "Behavior.Interactive";
        public const string LowBatteryThreshold = "Notifications.LowBatteryThreshold";
        public const string NotificationsEnabled = "Notifications.Enabled";
        public const string NotifyLowBattery = "Notifications.LowBattery";
        public const string NotifyConnection = "Notifications.Connection";
        public const string NotifyFullyCharged = "Notifications.FullyCharged";
        public const string BlinkWhenLow = "Notifications.BlinkWhenLow";
        public const string Language = "System.Language";
        public const string StartWithWindows = "System.StartWithWindows";
        public const string CheckForUpdates = "System.CheckForUpdates";
        public const string Theme = "Appearance.Theme";
        public const string PillStyle = "Appearance.WidgetStyle";
        public const string PillContent = "Appearance.VisibleElements";
        public const string PillLayout = "Appearance.Layout";
        public const string BatteryOrientation = "Appearance.BatteryOrientation";
        public const string BackgroundOpacity = "Appearance.BackgroundOpacity";
        public const string IconSizeAuto = "Appearance.IconSizeAuto";
        public const string IconScale = "Appearance.IconScale";
        public const string ConnectionEffect = "Appearance.ConnectionEffect";
        public const string ConnectionSound = "Appearance.ConnectionSound";
        public const string BatteryColorHigh = "Appearance.BatteryColorHigh";
        public const string BatteryColorMedium = "Appearance.BatteryColorMedium";
        public const string BatteryColorLow = "Appearance.BatteryColorLow";

        /// <summary>Settings that change how the pill looks (it is rebuilt and measured again).</summary>
        internal static readonly string[] PillLook =
        [
            LowBatteryThreshold, BlinkWhenLow, Theme, PillStyle, PillContent, PillLayout, BatteryOrientation,
            BackgroundOpacity, IconSizeAuto, IconScale, BatteryColorHigh, BatteryColorMedium, BatteryColorLow,
        ];

        /// <summary>Settings that change the battery icons of the app window's device cards.</summary>
        internal static readonly string[] BatteryLook =
            [LowBatteryThreshold, BatteryOrientation, BatteryColorHigh, BatteryColorMedium, BatteryColorLow];

        /// <summary>
        /// Settings stored under their own key, which <see cref="ResetToDefaults"/> removes. A new key belongs here
        /// unless it is listed in <see cref="NotSimple"/> (a test checks that every key is in exactly one).
        /// </summary>
        internal static readonly string[] Simple =
        [
            PillMode, PillMonitor, WarnWhenNoRoom, AlwaysOnTop, HideOnHover, PillInteractive,
            LowBatteryThreshold, NotificationsEnabled, NotifyLowBattery, NotifyConnection,
            NotifyFullyCharged, BlinkWhenLow, Language, CheckForUpdates,
            Theme, PillStyle, PillContent, PillLayout, BatteryOrientation, BackgroundOpacity, IconSizeAuto,
            IconScale, ConnectionEffect, ConnectionSound, BatteryColorHigh, BatteryColorMedium, BatteryColorLow,
        ];

        /// <summary>
        /// Keys that are not one stored value: the pill position is stored under the older keys
        /// <c>TaskbarPill.Anchor</c> / <c>.OffsetDip</c> / <c>.Monitor</c> and reset on its own; autostart is owned by
        /// Windows and never reset.
        /// </summary>
        internal static readonly string[] NotSimple = [PillPosition, StartWithWindows];
    }

    // Stored separately so that the position written by earlier versions is still read.
    private const string PillAnchorKey = "TaskbarPill.Anchor";
    private const string PillOffsetKey = "TaskbarPill.OffsetDip";
    private const string PillMonitorKey = "TaskbarPill.Monitor";

    private StartupTaskState? _autostartState;

    public event EventHandler<SettingChangedEventArgs>? Changed;

    /// <summary>Where the user dragged the taskbar pill; null (default) is left of the tray.</summary>
    public TaskbarPillPosition? PillPosition
    {
        get => LoadPillPosition();
        set
        {
            // A null (reset) always clears the keys, even ones that no longer read as valid.
            bool isStored = store.TryGet<string>(PillAnchorKey, out _);
            if (Equals(value, LoadPillPosition()) && (value is not null || !isStored)) return;
            SavePillPosition(value);
            Raise(Keys.PillPosition);
        }
    }

    /// <summary>
    /// Puts the pill on another monitor's taskbar: it becomes the monitor of the default spot, and a
    /// dragged position keeps its distance to the anchored edge on the new taskbar.
    /// </summary>
    public void MovePillToMonitor(string monitorId)
    {
        PillMonitorId = monitorId;
        if (PillPosition is { } position && position.MonitorId != monitorId)
            PillPosition = position with { MonitorId = monitorId };
    }

    /// <summary>Forgets the dragged position and the chosen monitor: the pill goes back left of the tray.</summary>
    public void ResetPillPosition()
    {
        PillPosition = null;
        PillMonitorId = null;
    }

    /// <summary>The thresholds for the battery colors, from <see cref="LowBatteryThreshold"/>.</summary>
    public BatteryLevels BatteryLevels => new(LowBatteryThreshold);

    /// <summary>The startup task is enabled (by the user or by policy). False until <see cref="LoadAutostartAsync"/>.</summary>
    public bool StartWithWindows => IAutostartService.IsOn(_autostartState);

    /// <summary>The user turned autostart off in Windows Settings; only they can turn it back on there.</summary>
    public bool IsStartWithWindowsBlockedByUser => _autostartState == StartupTaskState.DisabledByUser;

    /// <summary>Reads the autostart state from Windows.</summary>
    public async Task LoadAutostartAsync()
    {
        _autostartState = await autostart.GetStateAsync();
        Raise(Keys.StartWithWindows);
    }

    /// <summary>
    /// Turns autostart on or off. Returns false when Windows did not allow it (disabled by the user in
    /// Settings, by policy, or not available); <see cref="StartWithWindows"/> then keeps the real state.
    /// </summary>
    public async Task<bool> SetStartWithWindowsAsync(bool enable)
    {
        bool before = StartWithWindows;
        _autostartState = await autostart.SetAsync(enable);
        if (StartWithWindows != before) Raise(Keys.StartWithWindows);
        return StartWithWindows == enable;
    }

    /// <summary>
    /// Sets every stored setting back to its default, raising <see cref="Changed"/> for each that changes.
    /// Autostart is Windows' setting and stays as it is.
    /// </summary>
    public void ResetToDefaults()
    {
        PillPosition = null;
        foreach (string key in Keys.Simple)
        {
            if (!store.TryGet<object>(key, out _)) continue;
            store.Remove(key);
            Raise(key);
        }
    }

    private TaskbarPillPosition? LoadPillPosition()
    {
        if (!store.TryGet<string>(PillAnchorKey, out var anchorText)
            || !Enum.TryParse<TaskbarEdge>(anchorText, out var anchor)
            || !Enum.IsDefined(anchor)
            || !store.TryGet<double>(PillOffsetKey, out var offset)
            || !double.IsFinite(offset) || offset < 0)
            return null;
        string? monitor = store.TryGet<string>(PillMonitorKey, out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;
        return new TaskbarPillPosition(anchor, offset, monitor);
    }

    private void SavePillPosition(TaskbarPillPosition? position)
    {
        if (position is null)
        {
            store.Remove(PillAnchorKey);
            store.Remove(PillOffsetKey);
            store.Remove(PillMonitorKey);
            return;
        }
        store.Set(PillAnchorKey, position.Anchor.ToString());
        store.Set(PillOffsetKey, position.OffsetDip);
        if (position.MonitorId is { } monitor) store.Set(PillMonitorKey, monitor);
        else store.Remove(PillMonitorKey);
    }

    private void Raise(string key) => Changed?.Invoke(this, new SettingChangedEventArgs(key));
}
