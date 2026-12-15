using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// Arctis GameBuds through their USB-C dongle (as documented by HeadsetControl): status request 00 B0; the
/// reply holds a state and a level per bud. The lower level of the buds that are out of the case is shown;
/// with both buds in the case the device counts as offline. The case's own battery is not reported.
/// </summary>
internal sealed class SteelSeriesGameBudsProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "steelseries-gamebuds";
    private const int LeftStatus = 3;
    private const int RightStatus = 4;
    private const int LeftLevel = 5;
    private const int RightLevel = 6;
    private const byte BudActive = 0x03; // out of the case; 0x02 = docked / off

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new([0x00, 0xB0], r => HidReport.StartsWith(r, [0xB0], RightLevel + 1))];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var r = replies[0];
        var levels = new List<int>();
        if (r[LeftStatus] == BudActive) levels.Add(r[LeftLevel]);
        if (r[RightStatus] == BudActive) levels.Add(r[RightLevel]);
        if (levels.Count == 0) return null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection,
            new BatteryState(Math.Min(levels.Min(), 100), false));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) =>
        HidReport.Pick(reply, LeftStatus, RightStatus, LeftLevel, RightLevel);

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => false;
}
