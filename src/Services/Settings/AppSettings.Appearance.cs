using System.Globalization;
using Windows.UI;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>The settings of the "Aussehen" tab: one stored key each, with its default.</summary>
public sealed partial class AppSettings
{
    public const int MinBackgroundOpacity = 0;
    public const int MaxBackgroundOpacity = 100;
    public const int MinIconScale = 50;
    public const int MaxIconScale = 150;
    public const int DefaultIconScale = 100;

    // ---- Erscheinungsbild ----

    public AppTheme Theme
    {
        get => GetEnum(Keys.Theme, AppTheme.System);
        set => SetEnum(Keys.Theme, value, AppTheme.System);
    }

    public PillStyle PillStyle
    {
        get => GetEnum(Keys.PillStyle, PillStyle.Framed);
        set => SetEnum(Keys.PillStyle, value, PillStyle.Framed);
    }

    public PillContent PillContent
    {
        get => GetEnum(Keys.PillContent, PillContent.Auto);
        set => SetEnum(Keys.PillContent, value, PillContent.Auto);
    }

    public PillLayout PillLayout
    {
        get => GetEnum(Keys.PillLayout, PillLayout.Auto);
        set => SetEnum(Keys.PillLayout, value, PillLayout.Auto);
    }

    public BatteryOrientation BatteryOrientation
    {
        get => GetEnum(Keys.BatteryOrientation, BatteryOrientation.Horizontal);
        set => SetEnum(Keys.BatteryOrientation, value, BatteryOrientation.Horizontal);
    }

    /// <summary>Percent (0–100) of a solid, theme-colored plate behind the pill; 0 (default) is none.</summary>
    public int BackgroundOpacity
    {
        get => GetInt(Keys.BackgroundOpacity, MinBackgroundOpacity, MaxBackgroundOpacity, MinBackgroundOpacity);
        set => SetInt(Keys.BackgroundOpacity, value, MinBackgroundOpacity, MaxBackgroundOpacity, MinBackgroundOpacity);
    }

    // ---- Symbole und Animationen ----

    /// <summary>Icons in their standard size (default); off: <see cref="IconScale"/> applies.</summary>
    public bool IconSizeAuto
    {
        get => GetBool(Keys.IconSizeAuto, true);
        set => SetBool(Keys.IconSizeAuto, value, true);
    }

    /// <summary>Icon size in percent of the standard size (50–150), when <see cref="IconSizeAuto"/> is off.</summary>
    public int IconScale
    {
        get => GetInt(Keys.IconScale, MinIconScale, MaxIconScale, DefaultIconScale);
        set => SetInt(Keys.IconScale, value, MinIconScale, MaxIconScale, DefaultIconScale);
    }

    /// <summary>The icon size that applies: 1 with "Auto", else <see cref="IconScale"/> / 100.</summary>
    public double EffectiveIconScale => IconSizeAuto ? 1.0 : IconScale / 100.0;

    public ConnectionEffect ConnectionEffect
    {
        get => GetEnum(Keys.ConnectionEffect, ConnectionEffect.None);
        set => SetEnum(Keys.ConnectionEffect, value, ConnectionEffect.None);
    }

    /// <summary>Play the Windows sounds "Device connect" / "Device disconnect" when a device comes or goes.</summary>
    public bool ConnectionSound
    {
        get => GetBool(Keys.ConnectionSound, false);
        set => SetBool(Keys.ConnectionSound, value, false);
    }

    /// <summary>Color above the warning threshold; null (default) is the theme's text color.</summary>
    public Color? BatteryColorHigh
    {
        get => GetColor(Keys.BatteryColorHigh);
        set => SetColor(Keys.BatteryColorHigh, value);
    }

    /// <summary>Color at or below the warning threshold; null (default) is orange.</summary>
    public Color? BatteryColorMedium
    {
        get => GetColor(Keys.BatteryColorMedium);
        set => SetColor(Keys.BatteryColorMedium, value);
    }

    /// <summary>Color at or below the critical level; null (default) is red.</summary>
    public Color? BatteryColorLow
    {
        get => GetColor(Keys.BatteryColorLow);
        set => SetColor(Keys.BatteryColorLow, value);
    }

    /// <summary>Back to the theme colors for all three levels.</summary>
    public void ResetBatteryColors()
    {
        BatteryColorHigh = null;
        BatteryColorMedium = null;
        BatteryColorLow = null;
    }

    /// <summary>Thresholds, colors and orientation of the battery icons (pill and app window).</summary>
    public BatteryLook BatteryLook => new(
        BatteryLevels,
        new BatteryPalette(BatteryColorHigh, BatteryColorMedium, BatteryColorLow),
        BatteryOrientation == BatteryOrientation.Vertical);

    // ---- Helpers ----

    private int GetInt(string key, int min, int max, int fallback) =>
        store.TryGet<int>(key, out var v) && v >= min && v <= max ? v : fallback;

    private void SetInt(string key, int value, int min, int max, int fallback)
    {
        int clamped = Math.Clamp(value, min, max);
        if (clamped == GetInt(key, min, max, fallback)) return;
        if (clamped == fallback) store.Remove(key);
        else store.Set(key, clamped);
        Raise(key);
    }

    /// <summary>Stored as "#AARRGGBB".</summary>
    private Color? GetColor(string key) =>
        store.TryGet<string>(key, out var text) && text is ['#', .. var hex] && hex.Length == 8
        && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb)
            ? Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb)
            : null;

    private void SetColor(string key, Color? value)
    {
        if (value == GetColor(key)) return;
        if (value is { } c) store.Set(key, $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
        else store.Remove(key);
        Raise(key);
    }
}
