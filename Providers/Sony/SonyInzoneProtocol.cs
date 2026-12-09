using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Sony;

/// <summary>
/// Sony INZONE dongles (H5, H9 II), as documented by HeadsetControl (lib/devices/protocols/sony_inzone_protocol.hpp):
/// Sony's vendor HCI commands in report 0x02. The request is a GET of BATTERY_INFO (event 0x04) from the PC (1) to
/// the headset side of the dongle (4): 02 0C 01 00FC 08 96C3 41 04 01 [transaction id, LE] [checksum]. The reply is a
/// vendor event (04 FF) with the same event id and transaction id, payload [charger] [percent]; 0xFF percent means
/// the headset is off. The transaction id is fixed at 2: the dongle's own pushes carry 1.
/// </summary>
internal sealed class SonyInzoneProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "sony-inzone";
    private const byte ReportId = 0x02;
    private const byte BatteryInfo = 0x04;
    private const byte TypeGet = 0x01;
    private const byte TypeReturn = 0x10;
    private const byte TypeNotifyActive = 0xA0;
    private const ushort TransactionId = 0x0002;
    private const int ChargerOffset = 13;
    private const int PercentOffset = 14;

    public static readonly byte[] BatteryRequest = Command(BatteryInfo, TypeGet, TransactionId);

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new(BatteryRequest, r => Event(r) is { Id: BatteryInfo, Type: TypeReturn or TypeNotifyActive, Transaction: TransactionId })];

    /// <summary>A vendor HCI command without payload (see the class summary for the layout).</summary>
    public static byte[] Command(byte eventId, byte type, ushort transaction)
    {
        byte[] report = [ReportId, 12, 0x01, 0x00, 0xFC, 8, 0x96, 0xC3, 0x41, eventId, type, (byte)transaction, (byte)(transaction >> 8), 0];
        int sum = 0;
        for (int i = 6; i <= 12; i++) sum += report[i];
        report[13] = (byte)sum;
        return report;
    }

    /// <summary>The header of a well-formed vendor event to the PC with a valid checksum; null for anything else.</summary>
    public static (byte Id, byte Type, ushort Transaction)? Event(byte[] report)
    {
        if (report.Length < 16 || report[0] != ReportId) return null;
        int length = report[1];
        if (length < 12 || length + 1 >= report.Length) return null;
        if (report[2] != 0x04 || report[3] != 0xFF || report[5] != 0x00 || report[6] != 0x96 || report[7] != 0xC3) return null;
        if (report[8] >> 4 != 0x1) return null;
        int sum = 0;
        for (int i = 5; i <= length; i++) sum += report[i];
        if ((byte)sum != report[length + 1]) return null;
        return (report[9], report[10], (ushort)(report[11] | report[12] << 8));
    }

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var reply = replies[0];
        if (reply[1] < PercentOffset) return null; // no payload
        int percent = reply[PercentOffset];
        if (percent > 100) return null; // 0xFF: headset off
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(percent, reply[ChargerOffset] != 0));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, ChargerOffset, PercentOffset);

    /// <summary>The dongle pushes other events (volume, chat mix, …): only battery events bring news.</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => Event(report) is not { Id: BatteryInfo };
}
