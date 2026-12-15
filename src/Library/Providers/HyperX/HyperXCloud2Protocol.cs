using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.HyperX;

/// <summary>
/// HyperX Cloud II Wireless (HP dongle), as documented by HeadsetControl: commands 06 FF BB &lt;cmd&gt;, the reply
/// echoes those four bytes. 02 = battery (percent at byte 7), 03 = charging (byte 4: 1 charging).
/// </summary>
internal sealed class HyperXCloud2Protocol : IHidBatteryProtocol
{
    public const string ProtocolId = "hyperx-cloud2";
    private const byte GetLevel = 0x02;
    private const byte GetCharging = 0x03;
    private const int LevelOffset = 7;
    private const int ChargingOffset = 4;

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) => [Query(GetLevel), Query(GetCharging)];

    private static HidQuery Query(byte command) =>
        new([0x06, 0xFF, 0xBB, command], r => HidReport.StartsWith(r, [0x06, 0xFF, 0xBB, command], LevelOffset + 1));

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        int level = replies[0][LevelOffset];
        if (level > 100) return null; // not a plausible reading
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(level, replies[1][ChargingOffset] == 1));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) =>
        reply[3] == GetLevel ? HidReport.Pick(reply, 3, LevelOffset) : HidReport.Pick(reply, 3, ChargingOffset);

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => HidReport.StartsWith(report, [0x06, 0xFF, 0xBB]);
}
