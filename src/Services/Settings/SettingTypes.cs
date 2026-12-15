namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>How the taskbar pill is placed.</summary>
public enum PillMode
{
    /// <summary>The user drags it anywhere along the taskbars (the saved position counts).</summary>
    Free,
    /// <summary>Always at the default spot next to the notification area (or the clock) of the chosen monitor; no dragging.</summary>
    Fixed,
}

/// <summary>The UI language; <see cref="Automatic"/> follows the Windows display language.</summary>
public enum AppLanguage
{
    Automatic,
    German,
    English,
}

/// <summary>Light or dark for the pill and the app window; <see cref="System"/> follows the Windows mode.</summary>
public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>How the pill is drawn ("Widget-Stil").</summary>
public enum PillStyle
{
    /// <summary>One rounded plate with a thin outline and dividers between the devices.</summary>
    Framed,
    /// <summary>No outline and no dividers: only the devices (and the background, if any).</summary>
    Frameless,
    /// <summary>One rounded capsule per device.</summary>
    Capsules,
}

/// <summary>What each device shows in the pill ("Sichtbare Elemente").</summary>
public enum PillContent
{
    /// <summary>Everything, and less (battery and percent, then percent only) when no gap is wide enough.</summary>
    Auto,
    IconBatteryPercent,
    BatteryPercent,
    PercentOnly,
    IconBattery,
}

/// <summary>How the devices are arranged in the pill ("Anordnung").</summary>
public enum PillLayout
{
    SingleRow,
    /// <summary>Two rows (2 × 2 for four devices) once there are three devices or more.</summary>
    Grid,
    /// <summary>One row, two rows when one row finds no gap wide enough (three devices or more).</summary>
    Auto,
}

/// <summary><c>OrientationLabel</c> of the battery icons.</summary>
public enum BatteryOrientation
{
    Horizontal,
    Vertical,
}

/// <summary>What a device's segment does when it connects or disconnects.</summary>
public enum ConnectionEffect
{
    None,
    /// <summary>A short highlight in the accent color.</summary>
    Flash,
    /// <summary>The segment fades in (and out when the device goes).</summary>
    Fade,
}
