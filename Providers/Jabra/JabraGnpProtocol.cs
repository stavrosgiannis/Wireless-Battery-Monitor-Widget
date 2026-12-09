using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Jabra;

/// <summary>
/// Jabra GN protocol, as documented by HeadsetControl (lib/devices/protocols/jabra_gnp_protocol.hpp): report 05,
/// [destination] [source 00] [sequence] [type &lt;&lt; 6 | length] [command] [sub-command] [payload]. The query is
/// GET 12 02 (headset battery) to the headset: address 04 behind a Link dongle, 08 for a headset on its USB cable
/// (<see cref="DeviceDescriptor.Variant"/>). The reply (type 3) echoes the sequence and carries [status bits, bit 0
/// charging] [percent]; a NACK (command FE) means the headset is off or out of range.
/// </summary>
internal sealed class JabraGnpProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "jabra-gnp";
    public const int HeadsetBehindDongle = 0x04;
    public const int HeadsetOnUsb = 0x08;

    private const byte ReportId = 0x05;
    private const byte Sequence = 0x5A; // fixed: the reply is recognized by it
    private const byte TypeGet = 0x01;
    private const byte TypeResponse = 0x03;
    private const byte Nack = 0xFE;
    private const int LengthOffset = 4;
    private const int CommandOffset = 5;
    private const int PayloadOffset = 7;

    public string Id => ProtocolId;

    public static byte[] BatteryRequest(int headset) => [ReportId, (byte)headset, 0x00, Sequence, TypeGet << 6 | 6, 0x12, 0x02];

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new(BatteryRequest(device.Variant), r => r.Length > PayloadOffset + 1 && r[0] == ReportId && r[3] == Sequence
            && r[LengthOffset] >> 6 == TypeResponse)];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var r = replies[0];
        int payload = (r[LengthOffset] & 0x3F) - 6;
        if (r[CommandOffset] == Nack || payload < 2) return null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(Math.Min((int)r[PayloadOffset + 1], 100), (r[PayloadOffset] & 0x01) != 0));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, CommandOffset, PayloadOffset, PayloadOffset + 1);

    /// <summary>Unsolicited events (type 0) may be a battery change; other responses are someone else's queries.</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) =>
        report.Length <= LengthOffset || report[0] != ReportId || report[LengthOffset] >> 6 != 0;
}
