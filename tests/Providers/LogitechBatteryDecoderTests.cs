using Wireless_Battery_Monitor_Widget.Core.Devices;
using static Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechBatteryDecoder;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class LogitechBatteryDecoderTests
{
    [Theory]
    [InlineData(55, 0, false)]
    [InlineData(80, 1, true)]  // charging
    [InlineData(90, 2, true)]  // slow charging
    [InlineData(100, 3, true)] // full, still on power
    [InlineData(40, 4, null)]  // error
    [InlineData(40, 9, null)]  // unknown
    public void UnifiedBattery_reads_percent_and_charging_status(int percent, byte status, bool? charging)
    {
        var state = Decode(FeatureUnifiedBattery, [(byte)percent, 0, status]);
        Assert.Equal(new BatteryState(percent, charging), state);
    }

    [Theory]
    [InlineData(0x08, 100)] // full
    [InlineData(0x04, 60)]  // good
    [InlineData(0x02, 20)]  // low
    [InlineData(0x01, 5)]   // critical
    [InlineData(0x0F, 100)] // the highest flag wins
    public void UnifiedBattery_without_percent_falls_back_to_level_flags(byte flags, int expected)
    {
        Assert.Equal(expected, Decode(FeatureUnifiedBattery, [0, flags, 0])!.Percent);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, null)]
    [InlineData(7, null)]
    public void BatteryStatus_maps_status_to_charging(byte status, bool? charging)
    {
        Assert.Equal(new BatteryState(70, charging), Decode(FeatureBatteryStatus, [70, 50, status]));
    }

    [Fact]
    public void UnifiedBattery_without_percent_or_flags_keeps_the_previous_level()
    {
        Assert.Null(Decode(FeatureUnifiedBattery, [0, 0, 1]));
        Assert.Equal(new BatteryState(64, true), Decode(FeatureUnifiedBattery, [0, 0, 1], new BatteryState(64, false)));
    }

    // Issue #26: MX Keys reports level 0 while charging.
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(4, true)]
    [InlineData(0, false)]
    public void BatteryStatus_level_0_keeps_the_previous_level(byte status, bool charging)
    {
        Assert.Equal(new BatteryState(72, charging), Decode(FeatureBatteryStatus, [0, 0, status], new BatteryState(72, false)));
    }

    [Fact]
    public void BatteryStatus_level_0_without_previous_level_is_no_reading()
    {
        Assert.Null(Decode(FeatureBatteryStatus, [0, 0, 1]));
    }

    [Fact]
    public void BatteryStatus_level_0_when_full_is_100()
    {
        Assert.Equal(new BatteryState(100, true), Decode(FeatureBatteryStatus, [0, 0, 3]));
    }

    [Theory]
    [InlineData(4186, 100)] // top of the curve
    [InlineData(4300, 100)] // above it
    [InlineData(3811, 50)]  // exact curve point
    [InlineData(3835, 55)]  // halfway between 3811 (50 %) and 3859 (60 %)
    [InlineData(4185, 99)]  // just below the top, rounded down
    [InlineData(4126, 94)]
    [InlineData(3700, 16)]
    [InlineData(3610, 3)]
    [InlineData(3540, 1)]
    [InlineData(3501, 0)]
    [InlineData(3500, 0)]   // bottom of the curve
    [InlineData(3400, 0)]   // below it
    public void BatteryVoltage_follows_the_discharge_curve(int millivolts, int expected)
    {
        var state = Decode(FeatureBatteryVoltage, [(byte)(millivolts >> 8), (byte)millivolts, 0]);
        Assert.Equal(expected, state!.Percent);
    }

    [Theory]
    [InlineData(0x80, true)]
    [InlineData(0x00, false)]
    [InlineData(0x7F, false)]
    public void BatteryVoltage_external_power_bit_means_charging(byte flags, bool charging)
    {
        Assert.Equal(charging, Decode(FeatureBatteryVoltage, [0x0F, 0x00, flags])!.IsCharging);
    }

    [Fact]
    public void Percent_above_100_is_clamped()
    {
        Assert.Equal(100, Decode(FeatureUnifiedBattery, [150, 0, 0])!.Percent);
        Assert.Equal(100, Decode(FeatureBatteryStatus, [255, 0, 0])!.Percent);
    }

    [Fact]
    public void Unknown_feature_decodes_to_null()
    {
        Assert.Null(Decode(0x2000, [50, 0, 0]));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 50 })]
    [InlineData(new byte[] { 50, 0 })]
    public void Too_short_reply_decodes_to_null(byte[] parameters)
    {
        Assert.Null(Decode(FeatureUnifiedBattery, parameters));
        Assert.Null(Decode(FeatureBatteryStatus, parameters));
        Assert.Null(Decode(FeatureBatteryVoltage, parameters));
    }

    [Theory]
    [InlineData(0, DeviceKind.Keyboard)]
    [InlineData(1, DeviceKind.Unknown)] // remote control
    [InlineData(2, DeviceKind.Keyboard)] // numpad
    [InlineData(3, DeviceKind.Mouse)]
    [InlineData(4, DeviceKind.Mouse)]   // trackpad
    [InlineData(5, DeviceKind.Mouse)]   // trackball
    [InlineData(8, DeviceKind.Headphones)]
    [InlineData(11, DeviceKind.Gamepad)]
    [InlineData(12, DeviceKind.Gamepad)]
    [InlineData(7, DeviceKind.Unknown)]
    public void KindFromDeviceType_maps_HIDPP_device_types(byte type, DeviceKind kind)
    {
        Assert.Equal(kind, KindFromDeviceType(type));
    }

    [Fact]
    public void StatusFunction_is_1_for_unified_battery_else_0()
    {
        Assert.Equal(1, StatusFunction(FeatureUnifiedBattery));
        Assert.Equal(0, StatusFunction(FeatureBatteryStatus));
        Assert.Equal(0, StatusFunction(FeatureBatteryVoltage));
    }

    [Fact]
    public void Features_are_tried_from_unified_to_voltage()
    {
        Assert.Equal([FeatureUnifiedBattery, FeatureBatteryStatus, FeatureBatteryVoltage], BatteryFeatures);
    }
}
