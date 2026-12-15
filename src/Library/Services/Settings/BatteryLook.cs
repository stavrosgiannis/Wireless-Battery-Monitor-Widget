using Windows.UI;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>
/// The user's battery level colors (<c>ColorsLabel</c>): high (above the warning threshold), medium (at
/// or below it) and low (critical). Null is the default: the text color of the theme for high, orange and
/// red for medium and low. Charging is always the Windows success green.
/// </summary>
public sealed record BatteryPalette(Color? High, Color? Medium, Color? Low)
{
    public static readonly Color DefaultMedium = Color.FromArgb(0xFF, 0xF7, 0x8C, 0x1E);
    public static readonly Color DefaultLow = Color.FromArgb(0xFF, 0xE8, 0x31, 0x2F);

    public static readonly BatteryPalette Default = new(null, null, null);
}

/// <summary>Everything that decides how a battery icon looks, apart from its level and size.</summary>
/// <param name="IsVertical">Nub on top, level rising from the bottom (<c>OrientationLabel</c>: <c>OrientationVertical</c>).</param>
public sealed record BatteryLook(BatteryLevels Levels, BatteryPalette Palette, bool IsVertical)
{
    public static readonly BatteryLook Default = new(BatteryLevels.Default, BatteryPalette.Default, false);
}
