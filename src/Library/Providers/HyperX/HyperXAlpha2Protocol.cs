using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.HyperX;

/// <summary>
/// HyperX Cloud Alpha 2 Wireless base station, as documented by HeadsetControl: request [cmd][sub], reply
/// [cmd + 1][sub]. 52 01 = connection (byte 2: 0 headset offline), 50 02 = battery (percent at byte 2,
/// byte 3: 1 charging). The battery is only asked when the headset is connected.
/// </summary>
internal sealed class HyperXAlpha2Protocol : IHidBatteryProtocol
{
    public const string ProtocolId = "hyperx-alpha2";

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
    [
        new([0x52, 0x01], r => HidReport.StartsWith(r, [0x53, 0x01], 3), StopIf: r => r[2] == 0x00),
        new([0x50, 0x02], r => HidReport.StartsWith(r, [0x51, 0x02], 4)),
    ];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (replies.Count < 2 || replies[0][2] == 0x00) return null;
        int level = replies[1][2];
        if (level > 100) return null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(level, replies[1][3] == 0x01));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, 0, 2, 3);

    /// <summary>Acknowledgements (FF …) and other replies of the base station.</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => report is [0xFF, ..];
}
