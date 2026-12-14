using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>HID++ 2.0 feature ids for batteries and the decoding of their replies.</summary>
internal static class LogitechBatteryDecoder
{
    public const ushort FeatureBatteryStatus = 0x1000;
    public const ushort FeatureBatteryVoltage = 0x1001;
    public const ushort FeatureUnifiedBattery = 0x1004;

    /// <summary>Battery features in order of preference.</summary>
    public static readonly ushort[] BatteryFeatures = [FeatureUnifiedBattery, FeatureBatteryStatus, FeatureBatteryVoltage];

    /// <summary>Function that returns the battery status: Unified Battery getStatus is 1, the others 0.</summary>
    public static byte StatusFunction(ushort feature) => feature == FeatureUnifiedBattery ? (byte)1 : (byte)0;

    /// <summary>
    /// The battery state in a status reply or battery event; null for an unknown feature, a too short reply, or a
    /// reply without a level when no earlier level is known.
    /// </summary>
    /// <param name="previous">The last reading of this device. Some devices (e.g. MX Keys on Battery Status) report
    /// level 0 while charging, meaning "unknown": then the previous level is kept, with the new charging state.</param>
    public static BatteryState? Decode(ushort feature, byte[] p, BatteryState? previous = null)
    {
        if (p.Length < 3) return null;
        (int percent, bool? charging) = feature switch
        {
            // stateOfCharge, levelFlags, chargingStatus, externalPower.
            // chargingStatus: 0 discharging, 1 charging, 2 slow charging, 3 full (still on power), 4 error.
            FeatureUnifiedBattery => (p[0] != 0 ? p[0] : PercentFromLevelFlags(p[1]), p[2] switch
            {
                0 => false,
                1 or 2 or 3 => true,
                _ => (bool?)null,
            }),
            // level, nextLevel, status: 0 discharging, 1 recharging, 2 almost full, 3 full, 4 slow recharge,
            // 5..7 charging errors. Level 0 means unknown (Solaar reads it that way too).
            FeatureBatteryStatus => (p[0] != 0 ? p[0] : p[2] == 3 ? 100 : Unknown, p[2] switch
            {
                0 => false,
                >= 1 and <= 4 => true,
                _ => (bool?)null,
            }),
            // voltage (big endian mV), flags (bit 7 = external power connected)
            FeatureBatteryVoltage => (PercentFromVoltage((p[0] << 8) | p[1]), (p[2] & 0x80) != 0),
            _ => (Invalid, null),
        };
        if (percent == Unknown) return previous is null ? null : new BatteryState(previous.Percent, charging);
        return percent < 0 ? null : new BatteryState(Math.Clamp(percent, 0, 100), charging);
    }

    private const int Invalid = -1;
    private const int Unknown = -2;

    /// <summary>x0005 Device Name &amp; Type, getDeviceType.</summary>
    public static DeviceKind KindFromDeviceType(byte type) => type switch
    {
        0 or 2 => DeviceKind.Keyboard,
        3 or 4 or 5 => DeviceKind.Mouse,
        8 => DeviceKind.Headphones,
        11 or 12 => DeviceKind.Gamepad,
        _ => DeviceKind.Unknown,
    };

    /// <summary>Some devices only report a coarse level (critical, low, good, full).</summary>
    private static int PercentFromLevelFlags(byte flags) =>
        (flags & 0x08) != 0 ? 100 : (flags & 0x04) != 0 ? 60 : (flags & 0x02) != 0 ? 20 : (flags & 0x01) != 0 ? 5 : Unknown;

    /// <summary>Typical single-cell Li-ion discharge curve (mV → %), as used by Logitech's own software.</summary>
    private static int PercentFromVoltage(int millivolts)
    {
        ReadOnlySpan<(int Mv, int Percent)> curve =
        [
            (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50),
            (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3579, 2), (3500, 0),
        ];
        if (millivolts >= curve[0].Mv) return 100;
        for (int i = 1; i < curve.Length; i++)
        {
            if (millivolts < curve[i].Mv) continue;
            var (hiMv, hiP) = curve[i - 1];
            var (loMv, loP) = curve[i];
            return loP + (millivolts - loMv) * (hiP - loP) / (hiMv - loMv);
        }
        return 0;
    }
}
