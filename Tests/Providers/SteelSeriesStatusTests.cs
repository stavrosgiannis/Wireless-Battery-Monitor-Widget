using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class SteelSeriesStatusTests
{
    private const string NovaProPath = @"\\?\HID#VID_1038&PID_12E0&MI_04#7&abc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private static byte[] Status(byte level, byte spare, byte state)
    {
        var r = new byte[64];
        r[0] = 0x06;
        r[1] = 0xB0;
        r[6] = level;
        r[7] = spare;
        r[15] = state;
        return r;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 12)]
    [InlineData(2, 25)]
    [InlineData(4, 50)]
    [InlineData(7, 87)]
    [InlineData(8, 100)]
    [InlineData(9, 100)]
    [InlineData(255, 100)]
    public void Level_0_to_8_becomes_percent(byte level, int percent)
    {
        Assert.Equal(percent, SteelSeriesStatus.ToPercent(level));
    }

    [Theory]
    [InlineData(0x02, true)]  // charging by cable
    [InlineData(0x08, false)] // online
    [InlineData(0x05, null)]  // unknown state
    public void Headset_state_gives_charging(byte state, bool? charging)
    {
        var device = SteelSeriesStatus.ToDevice(NovaProPath, Status(6, 0, state));
        Assert.Equal(new BatteryState(75, charging), device.Battery);
    }

    [Fact]
    public void Device_is_a_headset_on_a_base_station_named_by_product_id()
    {
        var device = SteelSeriesStatus.ToDevice(NovaProPath, Status(8, 0, 0x08));
        Assert.Equal(NovaProPath, device.Id);
        Assert.Equal("Arctis Nova Pro Wireless", device.Name);
        Assert.Equal(DeviceKind.Headphones, device.Kind);
        Assert.Equal(ConnectionType.BaseStation, device.Connection);
    }

    [Fact]
    public void Unknown_product_id_gets_the_fallback_name()
    {
        var device = SteelSeriesStatus.ToDevice(@"\\?\HID#VID_1038&PID_FFFF#x", Status(8, 0, 0x08));
        Assert.Equal("SteelSeries-Headset", device.Name);
    }

    [Theory]
    [InlineData(0)]   // empty slot or flat battery
    [InlineData(9)]   // garbage
    [InlineData(255)]
    public void Spare_battery_is_hidden_when_0_or_out_of_range(byte spare)
    {
        Assert.Empty(SteelSeriesStatus.ToDevice(NovaProPath, Status(8, spare, 0x08)).ExtraBatteries);
    }

    [Theory]
    [InlineData(1, 12, true)]
    [InlineData(4, 50, true)]
    [InlineData(8, 100, false)] // full: no longer charging
    public void Spare_battery_in_the_slot_charges_until_full(byte spare, int percent, bool charging)
    {
        var extra = Assert.Single(SteelSeriesStatus.ToDevice(NovaProPath, Status(8, spare, 0x08)).ExtraBatteries);
        Assert.Equal(new ExtraBattery(ExtraBatteryKind.ChargingSlot, new BatteryState(percent, charging)), extra);
    }

    [Fact]
    public void Offline_state_is_detected()
    {
        Assert.True(SteelSeriesStatus.IsOffline(Status(8, 0, 0x01)));
        Assert.False(SteelSeriesStatus.IsOffline(Status(8, 0, 0x08)));
    }

    [Fact]
    public void Status_reply_needs_the_request_bytes_and_the_state_byte()
    {
        Assert.True(SteelSeriesStatus.IsStatusReply(Status(8, 0, 8)));
        Assert.True(SteelSeriesStatus.IsStatusReply(Status(8, 0, 8)[..16]));
        Assert.False(SteelSeriesStatus.IsStatusReply(Status(8, 0, 8)[..15]));
        var other = Status(8, 0, 8);
        other[1] = 0xB7;
        Assert.False(SteelSeriesStatus.IsStatusReply(other));
    }

    [Fact]
    public void Fingerprint_holds_level_spare_and_state_only()
    {
        var a = Status(5, 3, 8);
        var b = Status(5, 3, 8);
        b[20] = 0xAA; // a byte that does not matter
        Assert.Equal(SteelSeriesStatus.Fingerprint(a), SteelSeriesStatus.Fingerprint(b));
        Assert.NotEqual(SteelSeriesStatus.Fingerprint(a), SteelSeriesStatus.Fingerprint(Status(4, 3, 8)));
    }

    [Fact]
    public void Same_status_gives_equal_devices()
    {
        // ReaderBatteryProvider only raises DevicesChanged when the list differs, so this must hold.
        Assert.Equal(SteelSeriesStatus.ToDevice(NovaProPath, Status(6, 4, 8)),
            SteelSeriesStatus.ToDevice(NovaProPath, Status(6, 4, 8)));
    }

    [Fact]
    public void Stations_are_polled_often_enough_to_notice_a_headset_switched_off_within_seconds() =>
        Assert.True(SteelSeriesDevices.PollInterval <= TimeSpan.FromSeconds(5));
}
