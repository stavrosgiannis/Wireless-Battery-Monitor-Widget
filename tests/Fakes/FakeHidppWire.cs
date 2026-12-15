using Wireless_Battery_Monitor_Widget.Providers.Logitech;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>
/// Puts a <see cref="FakeHidppChannel"/> (the HID++ logic of a receiver or device) on the wire: plugs its long
/// and short collections into a <see cref="FakeHidTransport"/> and answers the raw reports the real
/// <see cref="HidppChannel"/> writes, so the whole stack from finding the collections down to the report bytes
/// runs. Also builds the notifications a receiver or device sends on its own.
/// </summary>
internal static class FakeHidppWire
{
    public const ushort UsagePage = 0xFF00;
    public const ushort ShortUsage = 0x0001;
    public const ushort LongUsage = 0x0002;
    public const ushort BleUsagePage = 0xFF43;
    public const ushort BleUsage = 0x0202;

    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const int ShortLength = 7;
    private const int LongLength = 20;
    private const byte Hidpp10Error = 0x8F;
    private const byte ErrorInvalidAddress = 0x02;

    /// <summary>A USB endpoint: long collection at <paramref name="longPath"/>, short one (if any) at <paramref name="shortPath"/>.</summary>
    public static (FakeHidCollection Long, FakeHidCollection? Short) Attach(FakeHidTransport transport, FakeHidppChannel endpoint,
        string longPath, string? shortPath)
    {
        var longCollection = transport.Add(longPath, UsagePage, LongUsage);
        longCollection.Answer = request => AnswerLong(endpoint, request);
        if (shortPath is null) return (longCollection, null);
        var shortCollection = transport.Add(shortPath, UsagePage, ShortUsage);
        shortCollection.Answer = request => AnswerShort(endpoint, request);
        return (longCollection, shortCollection);
    }

    /// <summary>A Bluetooth LE device: HID++ long reports on the vendor collection FF43 / 0202, no short collection.</summary>
    public static FakeHidCollection AttachBle(FakeHidTransport transport, FakeHidppChannel endpoint, string path)
    {
        var collection = transport.Add(path, BleUsagePage, BleUsage);
        collection.Answer = request => AnswerLong(endpoint, request);
        return collection;
    }

    /// <summary>Requests the channel sent to the device (or receiver itself) at 0xFF asking for its protocol version: one per read.</summary>
    public static int Pings(FakeHidCollection longCollection) =>
        longCollection.Requests.Count(r => r is [LongReportId, Hidpp.DirectDeviceIndex, 0x00, var address, ..] && address >> 4 == 1);

    /// <summary>HID++ 1.0 0x41 from the receiver: the link of a slot came up or went down.</summary>
    public static byte[] LinkChanged(byte slot, bool connected) =>
        Pad([ShortReportId, slot, 0x41, 0x04, (byte)(connected ? 0x00 : 0x40)], ShortLength);

    /// <summary>A HID++ 2.0 feature event (software id 0), e.g. event 0 of Unified Battery.</summary>
    public static byte[] FeatureEvent(byte device, byte featureIndex, byte eventId, params byte[] parameters) =>
        Pad([LongReportId, device, featureIndex, (byte)(eventId << 4), .. parameters], LongLength);

    private static IEnumerable<byte[]> AnswerLong(FakeHidppChannel endpoint, byte[] r)
    {
        if (r is not [LongReportId, var device, var feature, var address, ..]) return [];
        var reply = endpoint.RequestAsync(device, feature, (byte)(address >> 4), CancellationToken.None, r[4..]).Result;
        if (reply is not { } answer) return []; // silent: the channel times out
        return answer.IsError
            ? [Pad([ShortReportId, device, Hidpp10Error, feature, address, answer.ErrorCode], ShortLength)]
            : [Pad([LongReportId, device, feature, address, .. answer.Parameters], LongLength)];
    }

    private static IEnumerable<byte[]> AnswerShort(FakeHidppChannel endpoint, byte[] r)
    {
        if (r is not [ShortReportId, Hidpp.DirectDeviceIndex, var subId, var register, ..]) return [];
        var value = endpoint.RegisterAsync(subId, register, CancellationToken.None, r[4..]).Result;
        return value is null
            ? [Pad([ShortReportId, Hidpp.DirectDeviceIndex, Hidpp10Error, subId, register, ErrorInvalidAddress], ShortLength)]
            : [Pad([ShortReportId, Hidpp.DirectDeviceIndex, subId, register, .. value], ShortLength)];
    }

    private static byte[] Pad(byte[] report, int length) => report.Length >= length ? report : [.. report, .. new byte[length - report.Length]];
}
