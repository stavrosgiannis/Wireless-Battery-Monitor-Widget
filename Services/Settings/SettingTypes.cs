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
