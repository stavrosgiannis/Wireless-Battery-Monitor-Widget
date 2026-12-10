using Wireless_Battery_Monitor_Widget.Providers.Logitech;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class HidppNotificationTests
{
    private const byte Short = 0x10;
    private const byte Long = 0x11;

    private static byte[] Report(byte reportId, byte device, byte subId, byte address, params byte[] parameters)
    {
        var r = new byte[reportId == Long ? 20 : 7];
        r[0] = reportId;
        r[1] = device;
        r[2] = subId;
        r[3] = address;
        parameters.CopyTo(r, 4);
        return r;
    }

    [Theory]
    [InlineData(0x00, true)]
    [InlineData(0x40, false)] // link not established
    [InlineData(0x41, false)]
    public void Link_notification_0x41_reports_the_link_state(byte flags, bool connected)
    {
        var parsed = HidppNotification.Parse(Report(Short, 2, 0x41, 0x04, flags));
        Assert.Equal(new HidppNotification.LinkChanged(2, connected), parsed);
    }

    [Fact]
    public void Unpairing_0x40_is_a_lost_link()
    {
        Assert.Equal(new HidppNotification.LinkChanged(3, false), HidppNotification.Parse(Report(Short, 3, 0x40, 0)));
    }

    [Fact]
    public void Feature_event_from_a_long_report_with_software_id_0()
    {
        var parsed = HidppNotification.Parse(Report(Long, 1, 0x06, 0x00, 77, 0, 1));
        var feature = Assert.IsType<HidppNotification.FeatureEvent>(parsed);
        Assert.Equal(1, feature.DeviceIndex);
        Assert.Equal(0x06, feature.FeatureIndex);
        Assert.Equal(0, feature.EventId);
        Assert.Equal(16, feature.Parameters.Length);
        Assert.Equal([77, 0, 1], feature.Parameters[..3]);
    }

    [Fact]
    public void Event_id_comes_from_the_high_nibble()
    {
        var parsed = HidppNotification.Parse(Report(Long, 1, 0x06, 0x10));
        Assert.Equal(1, Assert.IsType<HidppNotification.FeatureEvent>(parsed).EventId);
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0x0F)]
    [InlineData(0x1A)]
    public void Answer_to_a_request_is_not_a_notification(byte address)
    {
        Assert.Null(HidppNotification.Parse(Report(Long, 1, 0x06, address)));
    }

    [Theory]
    [InlineData(0x00)] // root feature
    [InlineData(0x80)] // register answers
    [InlineData(0x8F)] // errors
    [InlineData(0xFF)]
    public void Root_feature_and_register_answers_are_ignored(byte subId)
    {
        Assert.Null(HidppNotification.Parse(Report(Long, 1, subId, 0)));
    }

    [Fact]
    public void Feature_event_in_a_short_report_is_ignored()
    {
        Assert.Null(HidppNotification.Parse(Report(Short, 1, 0x06, 0)));
    }

    [Fact]
    public void Too_short_or_foreign_reports_are_ignored()
    {
        Assert.Null(HidppNotification.Parse([Short, 1, 0x41, 0, 0, 0]));
        Assert.Null(HidppNotification.Parse([]));
        Assert.Null(HidppNotification.Parse([0x20, 1, 0x41, 0, 0, 0, 0]));
    }
}
