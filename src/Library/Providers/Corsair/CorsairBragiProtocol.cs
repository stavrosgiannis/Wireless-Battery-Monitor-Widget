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
/// <para>
/// Mice and keyboards use unnumbered reports. The Virtuoso SE / XT headsets frame the same protocol on numbered
/// reports (HeadsetControl corsair_virtuoso_xt.hpp): the request goes out as report 02, the reply comes back as
/// report 01 with the device byte reduced to 1 (from the headset behind the receiver) or 0 (from the device itself).
/// Their receivers answer identity properties for themselves even without a headset, so they are not asked which
/// device is behind them: the battery level is the probe, and silence or an error means the headset is off.
/// </para>
/// <para>
/// One instance per framing and addressed device: <paramref name="behindReceiver"/> asks the first device behind a
/// receiver (device 1) instead of the device itself (device 0).
/// </para>
/// </summary>
internal sealed class CorsairBragiProtocol(string id, bool behindReceiver, byte outReportId = 0, byte? inReportId = null)
    : IHidBatteryProtocol
{
    /// <summary>A mouse or keyboard on its cable.</summary>
    public const string DeviceProtocolId = "corsair-bragi";
    /// <summary>A Slipstream receiver: asks which device is behind it, then that device.</summary>
    public const string ReceiverProtocolId = "corsair-bragi-receiver";
    /// <summary>The Virtuoso SE / XT headsets behind their receiver: Bragi on numbered reports 02 (out) and 01 (in).</summary>
    public const string HeadsetProtocolId = "corsair-bragi-headset";
    /// <summary>A Virtuoso headset that answers for itself (the XT on its cable).</summary>
    public const string HeadsetDirectProtocolId = "corsair-bragi-headset-direct";

    public static readonly IReadOnlyList<CorsairBragiProtocol> All =
    [
        new(DeviceProtocolId, behindReceiver: false),
        new(ReceiverProtocolId, behindReceiver: true),
        new(HeadsetProtocolId, behindReceiver: true, 0x02, 0x01),
        new(HeadsetDirectProtocolId, behindReceiver: false, 0x02, 0x01),
    ];

    /// <summary>Volume events the Virtuoso headsets send by themselves.</summary>
    private const byte VolumeEventReport = 0x0E;

    private const byte Magic = 0x08;
    private const byte Get = 0x02;
    public const byte PropertyBatteryLevel = 0x0F;
    public const byte PropertyBatteryStatus = 0x10;
    public const byte PropertyProductId = 0x12;
    private const byte StatusCharging = 0x01;
    private const int MinLength = 6;

    /// <summary>Offset of the device byte in a reply: 1 after a report id, else 0.</summary>
    private readonly int _at = inReportId is null ? 0 : 1;

    /// <summary>The Bragi device number asked: 0 the device itself, 1 the first device behind a receiver.</summary>
    private readonly int _child = behindReceiver ? 1 : 0;

    public string Id => id;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device)
    {
        HidQuery level = Query(_child, PropertyBatteryLevel), status = Query(_child, PropertyBatteryStatus);
        if (inReportId is not null) return [level with { StopIf = r => r[_at + 2] != 0 }, status];
        // Behind a receiver, ask first which device is there; an error or 0 means none is connected.
        return !behindReceiver ? [level, status]
            : [Query(_child, PropertyProductId) with { StopIf = r => r[2] != 0 || Value(r) is 0 or 0xFFFF }, level, status];
    }

    private HidQuery Query(int child, byte property) =>
        new([outReportId, (byte)(Magic | child), Get, property], r => r.Length >= MinLength + _at
            && (inReportId is not { } rid || r[0] == rid) && r[_at + 1] == Get && (r[_at] & 0x07) == child);

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        string name = device.Name;
        var kind = device.Kind;
        if (behindReceiver && inReportId is null)
        {
            if (replies.Count < 3) return null; // nothing behind the receiver
            if (CorsairDevices.Wireless(Value(replies[0])) is { } behind) (name, kind) = behind;
        }
        if (replies.Count < 2) return null; // the level query failed: nothing answers
        var level = replies[^2][_at..];
        var status = replies[^1][_at..];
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
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) =>
        inReportId is { } rid
            ? report.Length > 2 && (report[0] == VolumeEventReport || report[0] == rid && report[2] is 0x01 or Get)
            : report.Length > 1 && report[1] is 0x01 or Get;
}
