namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// An unsolicited HID++ report: sent by a receiver or device on its own, not as the answer to a request.
/// Answers carry the requester's software id (1..15) in the low nibble of the address byte; notifications
/// carry 0, which is how the two are told apart on a shared collection.
/// </summary>
internal abstract record HidppNotification(byte DeviceIndex)
{
    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const byte DeviceDisconnection = 0x40; // HID++ 1.0: device unpaired
    private const byte DeviceConnection = 0x41;    // HID++ 1.0: link established / lost
    private const byte LinkNotEstablished = 0x40;  // flag in the first parameter byte of 0x41
    private const byte FirstRegisterSubId = 0x80;  // 0x80..0x8F: register access answers and errors

    /// <summary>A receiver slot's wireless link came up or went down (device switched on/off, cable mode).</summary>
    public sealed record LinkChanged(byte DeviceIndex, bool IsConnected) : HidppNotification(DeviceIndex);

    /// <summary>A HID++ 2.0 feature event, e.g. a battery broadcast (event 0 of 0x1000 / 0x1001 / 0x1004).</summary>
    public sealed record FeatureEvent(byte DeviceIndex, byte FeatureIndex, byte EventId, byte[] Parameters)
        : HidppNotification(DeviceIndex);

    /// <summary>Returns the notification in <paramref name="r"/>, or null for answers and anything unknown.</summary>
    public static HidppNotification? Parse(byte[] r)
    {
        if (r.Length < 7 || r[0] is not (ShortReportId or LongReportId)) return null;
        byte device = r[1];
        byte subId = r[2];

        if (subId == DeviceConnection) return new LinkChanged(device, (r[4] & LinkNotEstablished) == 0);
        if (subId == DeviceDisconnection) return new LinkChanged(device, IsConnected: false);
        if (subId == 0 || subId >= FirstRegisterSubId) return null; // root feature, register answers, errors
        if (r[0] != LongReportId || (r[3] & 0x0F) != 0) return null; // answer to someone's request
        return new FeatureEvent(device, subId, (byte)(r[3] >> 4), r[4..]);
    }
}
