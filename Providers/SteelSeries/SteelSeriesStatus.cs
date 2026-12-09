using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// The Arctis Nova Pro base station's reply to the status request 06 B0, as documented by the
/// HeadsetControl project: the headset level (0..8) at byte 6 and the headset state at byte 15
/// (01 offline, 02 charging by cable, 08 online). Byte 7 is the spare battery in the base station's
/// charging slot on the same 0..8 scale (not read by HeadsetControl; Linux-Arctis-Manager names it
/// charge_slot_battery_charge / charger_batt_level, and its 06 B7 battery query returns the same value at
/// byte 3). The station can't tell an empty slot from a flat battery: both read 0 and are hidden.
/// It reports no charging flag for the slot; the slot charges whatever it holds, so a level below
/// full is shown as charging.
/// </summary>
internal static class SteelSeriesStatus
{
    public const byte RequestId = 0x06;
    public const byte Command = 0xB0;
    private const int LevelOffset = 6;
    private const int SpareLevelOffset = 7;
    private const int StateOffset = 15;
    private const byte StateOffline = 0x01;
    private const byte StateCableCharging = 0x02;
    private const byte StateOnline = 0x08;
    private const int MaxLevel = 8;

    /// <summary>True for the answer to 06 B0 (long enough to hold the state byte).</summary>
    public static bool IsStatusReply(byte[] report) =>
        report.Length > StateOffset && report[0] == RequestId && report[1] == Command;

    /// <summary>The headset is switched off or out of range.</summary>
    public static bool IsOffline(byte[] status) => status[StateOffset] == StateOffline;

    /// <summary>The fields that matter: headset level, slot level, headset state.</summary>
    public static byte[] Fingerprint(byte[] status) => [status[LevelOffset], status[SpareLevelOffset], status[StateOffset]];

    /// <summary>The headset, named by the product id in the path.</summary>
    public static WirelessDevice ToDevice(string path, byte[] status) => ToDevice(path, SteelSeriesDevices.NameOf(path), status);

    public static WirelessDevice ToDevice(string path, string name, byte[] status)
    {
        bool? charging = status[StateOffset] switch
        {
            StateCableCharging => true,
            StateOnline => false,
            _ => null,
        };
        var battery = new BatteryState(ToPercent(status[LevelOffset]), charging);
        return new WirelessDevice(path, name, DeviceKind.Headphones,
            ConnectionType.BaseStation, battery)
        {
            ExtraBatteries = new ValueList<ExtraBattery>(SpareBattery(status[SpareLevelOffset])),
        };
    }

    /// <summary>Level 0..8 in percent; anything above 8 counts as full.</summary>
    public static int ToPercent(byte level) => Math.Min((int)level, MaxLevel) * 100 / MaxLevel;

    /// <summary>The spare battery in the charging slot; none when the slot reads 0 or garbage.</summary>
    public static IEnumerable<ExtraBattery> SpareBattery(byte level)
    {
        if (level is > 0 and <= MaxLevel)
            yield return new ExtraBattery(ExtraBatteryKind.ChargingSlot, new BatteryState(ToPercent(level), level < MaxLevel));
    }
}
