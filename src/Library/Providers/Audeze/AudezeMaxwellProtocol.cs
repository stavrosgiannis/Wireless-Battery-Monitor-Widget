using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Audeze;

/// <summary>
/// Audeze Maxwell / Maxwell 2, as documented by HeadsetControl (lib/devices/audeze_maxwell_device.hpp). Messages
/// 05 [type] [length, LE] [body] travel in output report 06 and input report 07 as [id] [fragment length] 80
/// [fragment]. The battery request D6 0C 00 (type 5A) is acknowledged with 5B D6 0C [status] and answered with
/// 5D D6 0C 00 00 [percent]. The dongle hands out its input reports only on request, so they are polled every
/// 50 ms like Audeze's app does; a switched-off headset never answers.
/// </summary>
internal sealed class AudezeMaxwellProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "audeze-maxwell";
    private const byte ReportOut = 0x06;
    private const byte ReportIn = 0x07;
    private const byte RouteHeadset = 0x80;
    private const byte Marker = 0x05;
    private const byte TypeResponse = 0x5B;
    private const byte TypeResult = 0x5D;
    private const int FragmentOffset = 3;

    /// <summary>Output report 06: fragment of 7 bytes to the headset, message 05 5A 03 00 D6 0C 00.</summary>
    public static readonly byte[] BatteryRequest = [ReportOut, 0x07, RouteHeadset, Marker, 0x5A, 0x03, 0x00, 0xD6, 0x0C, 0x00];

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
    [
        new(BatteryRequest, r => Message(r) is { } m && (IsResult(m) || IsRefusal(m)))
        {
            Kind = HidQueryKind.PolledInput,
            ReplyReportId = ReportIn,
            ReplyDelay = TimeSpan.FromMilliseconds(50),
            Tries = 25,
        },
    ];

    /// <summary>The message in a one-fragment input report; null for anything else.</summary>
    private static byte[]? Message(byte[] report)
    {
        if (report.Length < FragmentOffset + 4 || report[0] != ReportIn) return null;
        int length = report[1];
        if (length < 4 || FragmentOffset + length > report.Length || report[FragmentOffset] != Marker) return null;
        var message = report.AsSpan(FragmentOffset, length).ToArray();
        return 4 + (message[2] | message[3] << 8) == message.Length ? message : null;
    }

    private static bool IsBattery(byte[] m) => m.Length >= 6 && m[4] == 0xD6 && m[5] == 0x0C;

    private static bool IsResult(byte[] m) => m[1] == TypeResult && IsBattery(m) && m.Length > 8;

    private static bool IsRefusal(byte[] m) => m[1] == TypeResponse && IsBattery(m) && m.Length > 6 && m[6] != 0;

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (Message(replies[0]) is not { } m || !IsResult(m)) return null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(Math.Min((int)m[8], 100), null));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => Message(reply) is { } m ? m : [];

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => true; // nothing is pushed
}
