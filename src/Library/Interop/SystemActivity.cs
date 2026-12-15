namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>Whether anyone can see the screen: the session is locked, or the display is off.</summary>
internal readonly record struct SystemActivity(bool IsSessionLocked, bool IsDisplayOff)
{
    /// <summary>Unlocked with the display on (dimmed counts as on).</summary>
    public bool IsActive => !IsSessionLocked && !IsDisplayOff;
}
