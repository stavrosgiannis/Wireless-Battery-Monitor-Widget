using Windows.ApplicationModel;
using Windows.UI;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class AppSettingsTests
{
    private readonly InMemorySettingsStore _store = new();
    private readonly FakeAutostart _autostart = new();
    private readonly AppSettings _settings;
    private readonly List<string> _changed = [];

    public AppSettingsTests()
    {
        _settings = new AppSettings(_store, _autostart);
        _settings.Changed += (_, e) => _changed.Add(e.Key);
    }

    [Fact]
    public void Empty_store_reads_the_defaults()
    {
        Assert.Null(_settings.PillPosition);
        Assert.Equal(PillMode.Free, _settings.PillMode);
        Assert.Null(_settings.PillMonitorId);
        Assert.True(_settings.WarnWhenNoRoom);
        Assert.True(_settings.AlwaysOnTop);
        Assert.False(_settings.HideOnHover);
        Assert.True(_settings.PillInteractive);
        Assert.Equal(20, _settings.LowBatteryThreshold);
        Assert.True(_settings.NotificationsEnabled);
        Assert.True(_settings.NotifyLowBattery);
        Assert.False(_settings.NotifyConnection);
        Assert.False(_settings.NotifyFullyCharged);
        Assert.False(_settings.BlinkWhenLow);
        Assert.Equal(AppLanguage.Automatic, _settings.Language);
        Assert.Equal(AppTheme.System, _settings.Theme);
        Assert.Equal(PillStyle.Framed, _settings.PillStyle);
        Assert.Equal(PillContent.Auto, _settings.PillContent);
        Assert.Equal(PillLayout.Auto, _settings.PillLayout);
        Assert.Equal(BatteryOrientation.Horizontal, _settings.BatteryOrientation);
        Assert.Equal(0, _settings.BackgroundOpacity);
        Assert.True(_settings.IconSizeAuto);
        Assert.Equal(100, _settings.IconScale);
        Assert.Equal(ConnectionEffect.None, _settings.ConnectionEffect);
        Assert.False(_settings.ConnectionSound);
        Assert.Null(_settings.BatteryColorHigh);
        Assert.Null(_settings.BatteryColorMedium);
        Assert.Null(_settings.BatteryColorLow);
        Assert.False(_settings.StartWithWindows);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(96)]
    [InlineData(-1)]
    public void Out_of_range_threshold_reads_as_default(int stored)
    {
        _store.Values[AppSettings.Keys.LowBatteryThreshold] = stored;
        Assert.Equal(20, _settings.LowBatteryThreshold);
    }

    [Fact]
    public void Value_of_the_wrong_type_reads_as_default()
    {
        _store.Values[AppSettings.Keys.LowBatteryThreshold] = "30";
        _store.Values[AppSettings.Keys.AlwaysOnTop] = "false";
        _store.Values[AppSettings.Keys.Theme] = 2;
        Assert.Equal(20, _settings.LowBatteryThreshold);
        Assert.True(_settings.AlwaysOnTop);
        Assert.Equal(AppTheme.System, _settings.Theme);
    }

    [Theory]
    [InlineData("Purple")]
    [InlineData("99")] // parses as a number but is no defined value
    [InlineData("")]
    public void Unknown_enum_value_reads_as_default(string stored)
    {
        _store.Values[AppSettings.Keys.Theme] = stored;
        Assert.Equal(AppTheme.System, _settings.Theme);
    }

    [Fact]
    public void Out_of_range_appearance_numbers_read_as_default()
    {
        _store.Values[AppSettings.Keys.BackgroundOpacity] = 101;
        _store.Values[AppSettings.Keys.IconScale] = 49;
        Assert.Equal(0, _settings.BackgroundOpacity);
        Assert.Equal(100, _settings.IconScale);
        _store.Values[AppSettings.Keys.IconScale] = 151;
        Assert.Equal(100, _settings.IconScale);
    }

    [Theory]
    [InlineData("#FF00")]
    [InlineData("red")]
    [InlineData("FF123456")]
    [InlineData("#GG123456")]
    [InlineData("#FF1234567")]
    public void Invalid_color_reads_as_default(string stored)
    {
        _store.Values[AppSettings.Keys.BatteryColorLow] = stored;
        Assert.Null(_settings.BatteryColorLow);
    }

    [Fact]
    public void Color_round_trips_as_AARRGGBB()
    {
        _settings.BatteryColorHigh = Color.FromArgb(0x80, 0x12, 0x34, 0xAB);
        Assert.Equal("#801234AB", _store.Values[AppSettings.Keys.BatteryColorHigh]);
        Assert.Equal(Color.FromArgb(0x80, 0x12, 0x34, 0xAB), _settings.BatteryColorHigh);

        _settings.ResetBatteryColors();
        Assert.Empty(_store.Values);
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(200, 95)]
    [InlineData(35, 35)]
    public void Threshold_is_clamped_when_set(int value, int expected)
    {
        _settings.LowBatteryThreshold = value;
        Assert.Equal(expected, _settings.LowBatteryThreshold);
    }

    [Fact]
    public void Number_settings_are_clamped_when_set()
    {
        _settings.BackgroundOpacity = 150;
        _settings.IconScale = 10;
        Assert.Equal(100, _settings.BackgroundOpacity);
        Assert.Equal(50, _settings.IconScale);
    }

    [Fact]
    public void Default_values_are_not_stored()
    {
        _settings.NotifyConnection = true;
        _settings.Theme = AppTheme.Dark;
        _settings.IconScale = 120;
        _settings.LowBatteryThreshold = 30;
        Assert.Equal(4, _store.Values.Count);

        _settings.NotifyConnection = false;
        _settings.Theme = AppTheme.System;
        _settings.IconScale = 100;
        _settings.LowBatteryThreshold = 20;
        Assert.Empty(_store.Values);
    }

    [Fact]
    public void Setting_the_current_value_raises_nothing()
    {
        _settings.NotificationsEnabled = true;
        _settings.LowBatteryThreshold = 20;
        _settings.Theme = AppTheme.System;
        _settings.PillMonitorId = "  ";
        Assert.Empty(_changed);
        Assert.Empty(_store.Values);
    }

    [Fact]
    public void A_real_change_raises_its_key_once()
    {
        _settings.HideOnHover = true;
        _settings.HideOnHover = true;
        _settings.PillStyle = PillStyle.Capsules;
        Assert.Equal([AppSettings.Keys.HideOnHover, AppSettings.Keys.PillStyle], _changed);
    }

    [Fact]
    public void EffectiveIconScale_follows_auto()
    {
        _settings.IconScale = 150;
        Assert.Equal(1.0, _settings.EffectiveIconScale);
        _settings.IconSizeAuto = false;
        Assert.Equal(1.5, _settings.EffectiveIconScale);
    }

    [Fact]
    public void BatteryLevels_and_look_follow_the_settings()
    {
        _settings.LowBatteryThreshold = 40;
        _settings.BatteryOrientation = BatteryOrientation.Vertical;
        Assert.Equal(40, _settings.BatteryLevels.Low);
        Assert.Equal(20, _settings.BatteryLook.Levels.Critical);
        Assert.True(_settings.BatteryLook.IsVertical);
    }

    // ---- Pill position ----

    [Fact]
    public void Pill_position_round_trips()
    {
        var position = new TaskbarPillPosition(TaskbarEdge.Right, 120.5, "monitor-1");
        _settings.PillPosition = position;
        Assert.Equal(position, _settings.PillPosition);
        Assert.Equal([AppSettings.Keys.PillPosition], _changed);

        _settings.PillPosition = position;
        Assert.Single(_changed);
    }

    [Fact]
    public void Pill_position_without_monitor_removes_the_monitor_key()
    {
        _settings.PillPosition = new TaskbarPillPosition(TaskbarEdge.Left, 10, "m");
        _settings.PillPosition = new TaskbarPillPosition(TaskbarEdge.Left, 10);
        Assert.Null(_settings.PillPosition!.MonitorId);
        Assert.Equal(2, _store.Values.Count);
    }

    [Theory]
    [InlineData("Left", -1.0)]
    [InlineData("Left", double.NaN)]
    [InlineData("Left", double.PositiveInfinity)]
    [InlineData("Middle", 10.0)]
    [InlineData("5", 10.0)]
    public void Invalid_stored_position_reads_as_null(string anchor, double offset)
    {
        _store.Values["TaskbarPill.Anchor"] = anchor;
        _store.Values["TaskbarPill.OffsetDip"] = offset;
        Assert.Null(_settings.PillPosition);
    }

    [Fact]
    public void Setting_null_clears_even_invalid_keys()
    {
        _store.Values["TaskbarPill.Anchor"] = "Middle";
        _store.Values["TaskbarPill.OffsetDip"] = 10.0;
        _store.Values["TaskbarPill.Monitor"] = "m";

        _settings.PillPosition = null;

        Assert.Empty(_store.Values);
        Assert.Equal([AppSettings.Keys.PillPosition], _changed);
    }

    [Fact]
    public void Setting_null_without_stored_position_raises_nothing()
    {
        _settings.PillPosition = null;
        Assert.Empty(_changed);
    }

    [Fact]
    public void MovePillToMonitor_keeps_the_offset()
    {
        _settings.PillPosition = new TaskbarPillPosition(TaskbarEdge.Left, 50, "a");
        _settings.MovePillToMonitor("b");
        Assert.Equal("b", _settings.PillMonitorId);
        Assert.Equal(new TaskbarPillPosition(TaskbarEdge.Left, 50, "b"), _settings.PillPosition);
    }

    [Fact]
    public void MovePillToMonitor_without_dragged_position_only_sets_the_monitor()
    {
        _settings.MovePillToMonitor("b");
        Assert.Equal("b", _settings.PillMonitorId);
        Assert.Null(_settings.PillPosition);
    }

    [Fact]
    public void ResetPillPosition_forgets_position_and_monitor()
    {
        _settings.PillPosition = new TaskbarPillPosition(TaskbarEdge.Left, 50, "a");
        _settings.PillMonitorId = "a";
        _settings.ResetPillPosition();
        Assert.Null(_settings.PillPosition);
        Assert.Null(_settings.PillMonitorId);
        Assert.Empty(_store.Values);
    }

    // ---- Reset ----

    [Fact]
    public async Task ResetToDefaults_clears_everything_but_autostart()
    {
        await _settings.SetStartWithWindowsAsync(true);
        _settings.PillPosition = new TaskbarPillPosition(TaskbarEdge.Left, 50, "a");
        _settings.PillMode = PillMode.Fixed;
        _settings.LowBatteryThreshold = 40;
        _settings.BatteryColorLow = Color.FromArgb(255, 1, 2, 3);
        _changed.Clear();

        _settings.ResetToDefaults();

        Assert.Empty(_store.Values);
        Assert.Equal(
            [AppSettings.Keys.PillPosition, AppSettings.Keys.PillMode, AppSettings.Keys.LowBatteryThreshold,
                AppSettings.Keys.BatteryColorLow],
            _changed);
        Assert.True(_settings.StartWithWindows);
        Assert.Equal(1, _autostart.SetCount);
    }

    [Fact]
    public void Every_simple_key_is_cleared_by_the_reset()
    {
        foreach (string key in AppSettings.Keys.Simple) _store.Values[key] = "x";
        _settings.ResetToDefaults();
        Assert.Empty(_store.Values);
        Assert.Equal(AppSettings.Keys.Simple, _changed);
    }

    [Fact]
    public void Every_key_is_either_simple_or_explicitly_not()
    {
        // A new setting must land in Keys.Simple (so that the reset clears it) or, deliberately, in Keys.NotSimple.
        var keys = typeof(AppSettings.Keys).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();
        Assert.NotEmpty(keys);
        Assert.Equal(keys.Order(), AppSettings.Keys.Simple.Concat(AppSettings.Keys.NotSimple).Order());
    }

    // ---- Autostart ----

    [Fact]
    public async Task Autostart_state_is_loaded_from_Windows()
    {
        _autostart.State = StartupTaskState.Enabled;
        await _settings.LoadAutostartAsync();
        Assert.True(_settings.StartWithWindows);
        Assert.Contains(AppSettings.Keys.StartWithWindows, _changed);
    }

    [Fact]
    public async Task Enabled_by_policy_counts_as_on()
    {
        _autostart.State = StartupTaskState.EnabledByPolicy;
        await _settings.LoadAutostartAsync();
        Assert.True(_settings.StartWithWindows);
    }

    [Fact]
    public async Task Disabled_by_user_is_reported_as_blocked()
    {
        _autostart.State = StartupTaskState.DisabledByUser;
        await _settings.LoadAutostartAsync();
        Assert.False(_settings.StartWithWindows);
        Assert.True(_settings.IsStartWithWindowsBlockedByUser);
    }

    [Fact]
    public async Task Turning_autostart_on_succeeds()
    {
        Assert.True(await _settings.SetStartWithWindowsAsync(true));
        Assert.True(_settings.StartWithWindows);
        Assert.Equal([AppSettings.Keys.StartWithWindows], _changed);
    }

    [Fact]
    public async Task Turning_autostart_on_fails_when_Windows_refuses()
    {
        _autostart.ForcedAnswer = StartupTaskState.DisabledByUser;
        Assert.False(await _settings.SetStartWithWindowsAsync(true));
        Assert.False(_settings.StartWithWindows);
        Assert.Empty(_changed);
    }

    [Fact]
    public async Task Autostart_not_available_reads_as_off()
    {
        _autostart.State = null;
        await _settings.LoadAutostartAsync();
        Assert.False(_settings.StartWithWindows);
        Assert.False(_settings.IsStartWithWindowsBlockedByUser);
    }
}
