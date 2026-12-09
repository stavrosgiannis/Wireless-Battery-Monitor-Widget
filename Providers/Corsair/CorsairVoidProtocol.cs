using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Corsair;

/// <summary>
/// Corsair Void / Void Pro / HS70 wireless headsets, as documented by HeadsetControl and the Linux driver
/// corsair-void: request report C9 64, status report 64. Byte 2 = level in percent (bit 7: microphone up),
/// byte 4 = state: 0 offline, 1 normal, 2 low, 4 / 5 charging. The headset also sends this report by itself.
/// </summary>
internal sealed class CorsairVoidProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "corsair-void";
    private const byte StatusReport = 0x64;
    private const int LevelOffset = 2;
    private const int StateOffset = 4;

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new([0xC9, StatusReport], r => HidReport.StartsWith(r, [StatusReport], StateOffset + 1))];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var r = replies[0];
        byte state = r[StateOffset];
        if (state == 0) return null;
        bool? charging = state switch
        {
            1 or 2 => false,
            4 or 5 => true,
            _ => null,
        };
        int level = Math.Min(r[LevelOffset] & 0x7F, 100);
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(level, charging));
    }

    /// <summary>Level without the microphone flag, and the state.</summary>
    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) =>
        [(byte)(reply[LevelOffset] & 0x7F), reply[StateOffset]];

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => false;
}
