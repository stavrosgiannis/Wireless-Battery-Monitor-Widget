using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Corsair;

/// <summary>
/// Corsair's "Bragi" protocol (newer mice and keyboards and their Slipstream receivers), as documented by ckb-next
/// (bragi_proto.h, bragi_common.c) and OpenRGB (CorsairPeripheralV2Controller). A request is
/// [0x08 | device] 02 [property]: "get property"; device 0 is the device itself, 1 the first device behind a
/// receiver. The reply is [device] 02 [error] [value, little endian]. Properties read here: 0x12 product id (which
/// device is behind the receiver), 0x0F battery level (0..1000), 0x10 battery status (1 charging, 2 discharging,
/// 3 full). Nothing is ever set.
/// </summary>
internal sealed class CorsairBragiProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "corsair-bragi";
    /// <summary><see cref="DeviceDescriptor.Variant"/> of a receiver: ask the first device behind it.</summary>
    public const int ReceiverChild = 1;

    private const byte Magic = 0x08;
    private const byte Get = 0x02;
    public const byte PropertyBatteryLevel = 0x0F;
    public const byte PropertyBatteryStatus = 0x10;
    public const byte PropertyProductId = 0x12;
    private const byte StatusCharging = 0x01;
    private const int MinLength = 6;

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device)
    {
        int child = device.Variant;
        HidQuery level = Query(child, PropertyBatteryLevel), status = Query(child, PropertyBatteryStatus);
        // Behind a receiver, ask first which device is there; an error or 0 means none is connected.
        return child == 0 ? [level, status]
            : [Query(child, PropertyProductId) with { StopIf = r => r[2] != 0 || Value(r) is 0 or 0xFFFF }, level, status];
    }

    private static HidQuery Query(int child, byte property) =>
        new([0x00, (byte)(Magic | child), Get, property], r => r.Length >= MinLength && r[1] == Get && (r[0] & 0x07) == child);

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        string name = device.Name;
        var kind = device.Kind;
        if (device.Variant != 0)
        {
            if (replies.Count < 3) return null; // nothing behind the receiver
            if (CorsairDevices.Wireless(Value(replies[0])) is { } behind) (name, kind) = behind;
        }
        var level = replies[^2];
        var status = replies[^1];
        if (level[2] != 0) return null;
        bool? charging = status[2] == 0 ? status[3] == StatusCharging : null;
        return new WirelessDevice(path, name, kind, device.Connection,
            new BatteryState(Math.Clamp(Value(level) / 10, 0, 100), charging));
    }

    private static int Value(byte[] reply) => reply[3] | reply[4] << 8;

    /// <summary>
    /// A reply doesn't say which property it answers, so a listener can't tell news from the answer to our own
    /// next query: replies never trigger a read (the safety poll does).
    /// </summary>
    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => [];

    /// <summary>Notifications ([device] 01 …) and other answers carry nothing the reader needs to act on at once.</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => report.Length > 1 && report[1] is 0x01 or Get;
}
