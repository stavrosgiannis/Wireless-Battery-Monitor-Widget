using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Services.Notifications;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class BatteryAlertPolicyTests
{
    private const int Threshold = 20;
    private readonly FakeTimeProvider _time = new();
    private readonly BatteryAlertPolicy _policy;

    public BatteryAlertPolicyTests() => _policy = new BatteryAlertPolicy(_time);

    private void PastStartQuiet() => _time.Advance(BatteryAlertPolicy.QuietAfterStart + TimeSpan.FromSeconds(1));

    private List<AlertKind> Kinds(int threshold = Threshold, params WirelessDevice[] devices) =>
        _policy.Evaluate(devices, threshold).Alerts.Select(a => a.Kind).ToList();

    private List<AlertKind> Battery(int percent, bool? charging = false, int threshold = Threshold) =>
        Kinds(threshold, Device("m", percent, charging));

    // ---- Low battery ----

    [Fact]
    public void Low_fires_once_at_the_threshold()
    {
        Assert.Equal([AlertKind.LowBattery], Battery(20));
        Assert.Empty(Battery(19));
        Assert.Empty(Battery(5));
    }

    [Fact]
    public void Above_the_threshold_is_not_low()
    {
        Assert.Empty(Battery(21));
    }

    [Fact]
    public void Low_is_armed_again_only_at_threshold_plus_5()
    {
        Assert.Equal([AlertKind.LowBattery], Battery(20));
        Assert.Empty(Battery(24));
        Assert.Empty(Battery(20)); // 24 did not re-arm
        Assert.Empty(Battery(25));
        Assert.Equal([AlertKind.LowBattery], Battery(20));
    }

    [Fact]
    public void Charging_device_is_never_low()
    {
        Assert.Empty(Battery(10, charging: true));
    }

    [Fact]
    public void A_short_charge_does_not_re_arm_low()
    {
        Assert.Equal([AlertKind.LowBattery], Battery(15));
        Assert.Empty(Battery(16, charging: true));
        Assert.Empty(Battery(15));
    }

    [Fact]
    public void Unknown_charging_state_counts_as_not_charging()
    {
        Assert.Equal([AlertKind.LowBattery], Battery(10, charging: null));
    }

    [Fact]
    public void Raising_the_threshold_above_the_level_fires()
    {
        Assert.Empty(Battery(25, threshold: 20));
        Assert.Equal([AlertKind.LowBattery], Battery(25, threshold: 30));
    }

    [Fact]
    public void Each_device_has_its_own_state()
    {
        Assert.Equal([AlertKind.LowBattery], Kinds(Threshold, Device("a", 10)));
        var alerts = _policy.Evaluate([Device("a", 10), Device("b", 10)], Threshold).Alerts;
        Assert.Equal("b", Assert.Single(alerts).Device.Id);
    }

    // ---- Fully charged ----

    [Fact]
    public void Full_fires_once_at_100_while_charging()
    {
        Assert.Equal([AlertKind.FullyCharged], Battery(100, charging: true));
        Assert.Empty(Battery(100, charging: true));
    }

    [Fact]
    public void Full_needs_charging()
    {
        Assert.Empty(Battery(100, charging: false));
        Assert.Empty(Battery(100, charging: null));
    }

    [Fact]
    public void Full_is_armed_again_below_95()
    {
        Assert.Equal([AlertKind.FullyCharged], Battery(100, charging: true));
        Assert.Empty(Battery(95));
        Assert.Empty(Battery(100, charging: true));
        Assert.Empty(Battery(94));
        Assert.Equal([AlertKind.FullyCharged], Battery(100, charging: true));
    }

    [Fact]
    public void Device_without_battery_value_gets_no_battery_alerts()
    {
        Assert.Empty(Kinds(Threshold, Device("m", percent: null)));
    }

    // ---- Connect / disconnect ----

    [Fact]
    public void No_connect_alerts_in_the_first_seconds_after_start()
    {
        Assert.True(_policy.IsQuiet);
        var result = _policy.Evaluate([Device("a")], Threshold);
        Assert.Empty(result.Alerts);
        Assert.False(result.AnyConnected);
    }

    [Fact]
    public void Connect_and_disconnect_after_the_quiet_time()
    {
        _policy.Evaluate([Device("a")], Threshold);
        PastStartQuiet();
        Assert.False(_policy.IsQuiet);

        var connected = _policy.Evaluate([Device("a"), Device("b")], Threshold);
        Assert.Equal("b", Assert.Single(connected.Alerts, a => a.Kind == AlertKind.Connected).Device.Id);
        Assert.True(connected.AnyConnected);
        Assert.False(connected.AnyDisconnected);

        var gone = _policy.Evaluate([Device("b")], Threshold);
        Assert.Equal("a", Assert.Single(gone.Alerts, a => a.Kind == AlertKind.Disconnected).Device.Id);
        Assert.False(gone.AnyConnected);
        Assert.True(gone.AnyDisconnected);
    }

    [Fact]
    public void Disconnect_reports_the_device_as_last_seen()
    {
        PastStartQuiet();
        _policy.Evaluate([Device("a", 33)], Threshold);
        var gone = _policy.Evaluate([], Threshold);
        Assert.Equal(33, Assert.Single(gone.Alerts).Device.Battery!.Percent);
    }

    [Fact]
    public void QuietFor_suppresses_connect_alerts_again()
    {
        PastStartQuiet();
        _policy.QuietFor(TimeSpan.FromSeconds(30));
        Assert.Empty(_policy.Evaluate([Device("a")], Threshold).Alerts);
        _time.Advance(TimeSpan.FromSeconds(31));
        Assert.Single(_policy.Evaluate([Device("a"), Device("b")], Threshold).Alerts);
    }

    [Fact]
    public void Connected_comes_before_the_battery_alert_of_the_same_device()
    {
        PastStartQuiet();
        Assert.Equal([AlertKind.Connected, AlertKind.LowBattery], Kinds(Threshold, Device("a", 10)));
    }

    [Fact]
    public void Reconnected_device_alerts_low_again()
    {
        PastStartQuiet();
        Assert.Contains(AlertKind.LowBattery, Kinds(Threshold, Device("a", 10)));
        Kinds(Threshold);
        Assert.Contains(AlertKind.LowBattery, Kinds(Threshold, Device("a", 10)));
    }

    [Fact]
    public void Low_battery_alerts_also_fire_while_quiet()
    {
        Assert.True(_policy.IsQuiet);
        Assert.Equal([AlertKind.LowBattery], Battery(10));
    }

    [Fact]
    public void Duplicate_ids_count_once()
    {
        PastStartQuiet();
        var alerts = _policy.Evaluate([Device("a", 10), Device("a", 10)], Threshold).Alerts;
        Assert.Equal([AlertKind.Connected, AlertKind.LowBattery], alerts.Select(a => a.Kind));
    }

    // ---- Switches ----

    [Fact]
    public void Master_switch_off_allows_nothing()
    {
        var off = new AlertSwitches(false, true, true, true);
        Assert.All(Enum.GetValues<AlertKind>(), kind => Assert.False(off.Allows(kind)));
    }

    [Theory]
    [InlineData(AlertKind.LowBattery, true, false, false)]
    [InlineData(AlertKind.FullyCharged, false, true, false)]
    [InlineData(AlertKind.Connected, false, false, true)]
    [InlineData(AlertKind.Disconnected, false, false, true)]
    public void Each_switch_allows_its_kind_only(AlertKind kind, bool low, bool full, bool connection)
    {
        var switches = new AlertSwitches(true, low, full, connection);
        foreach (var other in Enum.GetValues<AlertKind>())
        {
            bool sameSwitch = other == kind
                || (kind is AlertKind.Connected or AlertKind.Disconnected && other is AlertKind.Connected or AlertKind.Disconnected);
            Assert.Equal(sameSwitch, switches.Allows(other));
        }
    }

    [Fact]
    public void Events_are_tracked_while_their_switch_is_off()
    {
        // The policy reports the low event even if the user has low alerts off at that moment...
        Assert.Equal([AlertKind.LowBattery], Battery(10));
        // ...so switching them on later does not fire for the old event.
        Assert.Empty(Battery(10));
    }
}
