using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class SonyInzoneProtocolTests
{
    private static readonly DeviceDescriptor H5 = Wireless_Battery_Monitor_Widget.Providers.Sony.SonyDevices.Table[0];
    private static readonly Wireless_Battery_Monitor_Widget.Providers.Sony.SonyInzoneProtocol Protocol = new();

    /// <summary>A vendor event to the PC with a correct checksum, padded to the 64-byte report.</summary>
    private static byte[] Event(byte eventId, byte type, ushort transaction, params byte[] payload)
    {
        int length = 12 + payload.Length;
        var report = new byte[64];
        byte[] head = [0x02, (byte)length, 0x04, 0xFF, (byte)(8 + payload.Length), 0x00, 0x96, 0xC3, 0x14, eventId, type, (byte)transaction, (byte)(transaction >> 8)];
        head.CopyTo(report, 0);
        payload.CopyTo(report, 13);
        int sum = 0;
        for (int i = 5; i <= length; i++) sum += report[i];
        report[length + 1] = (byte)sum;
        return report;
    }

    [Fact]
    public void A_push_from_the_dongle_is_not_the_reply_but_a_battery_push_is_news()
    {
        var query = Protocol.Queries(H5)[0];
        var push = Event(0x04, 0xA0, 1, 0, 60);
        Assert.False(query.IsReply(push));
        Assert.False(Protocol.IsOtherReply(H5, push));
        Assert.True(Protocol.IsOtherReply(H5, Event(0x22, 0xA0, 1, 30))); // chat mix
    }

    [Fact]
    public void A_bad_checksum_is_no_reply()
    {
        var reply = Event(0x04, 0x10, 2, 0, 60);
        reply[15] ^= 0xFF;
        Assert.False(Protocol.Queries(H5)[0].IsReply(reply));
    }
}
