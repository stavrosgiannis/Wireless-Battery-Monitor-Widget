using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Logitech G headsets that answer HID++ on their own vendor collection (FF43) at a fixed feature index, as
/// documented by HeadsetControl (lib/devices/logitech_g533 / g633_g933_935 / gpro): request
/// 11 FF &lt;index&gt; &lt;function&gt;, reply with the same four bytes, battery voltage (big endian mV) at bytes 4..5
/// and the state at byte 6 (03 charging). An HID++ error reply (11 FF FF …) means the headset is off.
/// The voltage becomes a percentage on the headset's own curve.
/// </summary>
internal sealed class LogitechHeadsetProtocol(string id, byte featureIndex, byte function, VoltageCurve curve) : IHidBatteryProtocol
{
    private const byte LongReport = 0x11;
    private const byte Receiver = 0xFF;
    private const byte StateCharging = 0x03;

    public string Id { get; } = id;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new([LongReport, Receiver, featureIndex, function], IsReply)];

    /// <summary>The answer (same feature index and function) or an HID++ 2.0 error about this request.</summary>
    private bool IsReply(byte[] r) =>
        r.Length >= 7 && r[0] == LongReport
        && ((r[2] == featureIndex && r[3] == function) || (r[2] == 0xFF && r[3] == featureIndex));

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var r = replies[0];
        if (r[2] == 0xFF) return null; // HID++ error: headset off
        int millivolts = (r[4] << 8) | r[5];
        if (millivolts < curve.MinMillivolts) return null; // no plausible reading: off or out of range
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(curve.Percent(millivolts), r[6] == StateCharging));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, 2, 4, 5, 6);

    /// <summary>Other HID++ traffic on the collection (G HUB's own requests).</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => report is [LongReport or 0x10, ..];
}
