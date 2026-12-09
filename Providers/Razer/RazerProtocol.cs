using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Razer;

/// <summary>
/// Razer's 90-byte feature report protocol, as documented by openrazer and razer-battery-report (MIT):
/// [0] status, [1] transaction id, [2..3] remaining packets, [4] protocol type, [5] data size, [6] command class,
/// [7] command id, [8..87] arguments, [88] checksum (XOR of bytes 2..87), [89] reserved. Sent with report id 0.
/// Only two queries are sent: 07 80 (battery, argument 1 = 0..255) and 07 84 (charging, argument 1 ≠ 0).
/// </summary>
internal sealed class RazerProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "razer";
    public const int ReportLength = 90;
    private const byte CommandClass = 0x07;
    public const byte GetBattery = 0x80;
    public const byte GetCharging = 0x84;
    private const int Tries = 5; // like openrazer's razer_send_payload

    private const byte StatusSuccess = 0x02;
    private const byte StatusFailure = 0x03;
    private const byte StatusNotSupported = 0x05;
    private const int ClassOffset = 6;
    private const int IdOffset = 7;
    private const int ValueOffset = 9; // argument 1
    private const int ChecksumOffset = 88;

    public string Id => ProtocolId;

    /// <summary>A sleeping mouse answers "no response" while its receiver stays plugged in.</summary>
    public bool KeepLastWhenSilent => true;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device)
    {
        var model = RazerDevices.Model(device.ProductId);
        var battery = Query(model, GetBattery) with { StopIf = r => r[0] != StatusSuccess };
        return model.Charging ? [battery, Query(model, GetCharging)] : [battery];
    }

    private static HidQuery Query(RazerModel model, byte command) =>
        new(Request(model.TransactionId, command), r => IsFinalReply(r, command))
        {
            Kind = HidQueryKind.Feature,
            ReplyDelay = TimeSpan.FromTicks(model.WaitMicroseconds * TimeSpan.TicksPerMicrosecond),
            Tries = Tries,
        };

    /// <summary>The feature report for one query: report id 0, then the 90-byte request with its checksum.</summary>
    public static byte[] Request(byte transactionId, byte command)
    {
        var report = new byte[ReportLength];
        report[1] = transactionId;
        report[5] = 0x02; // data size
        report[ClassOffset] = CommandClass;
        report[IdOffset] = command;
        report[ChecksumOffset] = Checksum(report);
        return [0x00, .. report];
    }

    public static byte Checksum(byte[] report)
    {
        byte crc = 0;
        for (int i = 2; i < ChecksumOffset; i++) crc ^= report[i];
        return crc;
    }

    /// <summary>
    /// An answer to <paramref name="command"/> that will not change on asking again: success, failure or
    /// "not supported". Busy and "no response" (asleep) are asked again; a garbled report (bad checksum) too.
    /// </summary>
    private static bool IsFinalReply(byte[] reply, byte command) =>
        reply.Length >= ReportLength && reply[ClassOffset] == CommandClass && reply[IdOffset] == command
        && reply[0] is StatusSuccess or StatusFailure or StatusNotSupported
        && Checksum(reply) == reply[ChecksumOffset];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (replies[0][0] != StatusSuccess) return null;
        bool? charging = replies.Count > 1 && replies[1][0] == StatusSuccess ? replies[1][ValueOffset] != 0 : null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(Percent(replies[0][ValueOffset]), charging));
    }

    /// <summary>The raw 0..255 level as a rounded percentage.</summary>
    public static int Percent(byte raw) => (raw * 100 + 127) / 255;

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, 0, IdOffset, ValueOffset);

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => true; // nothing is listened to
}
