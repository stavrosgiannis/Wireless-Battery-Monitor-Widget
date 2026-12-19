namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// Which taskbar owns the pill's window (no WinUI here, so it is unit-tested). While Start, Search or
/// another shell flyout is open, Explorer lifts the taskbar out of the desktop's z-order band, where every
/// ordinary window lives (topmost or not), into the shell's band (ZBID_IMMERSIVE_MOGO), and no ordinary
/// window can get above it there: the pill would vanish behind the taskbar until it comes back down.
/// A window the taskbar owns is lifted along with it and stays above it, so the pill's window is owned by
/// the taskbar it sits on (with "always on top"; none without it).
/// The owner is only changed while neither the old nor the new taskbar is lifted: a window whose owner
/// changes meanwhile is left behind in the shell's band, hidden, once the flyout closes.
/// </summary>
internal static class PillOwner
{
    /// <summary>The window that should own the pill from now on (0: none), or null to keep the current owner for now.</summary>
    /// <param name="current">The taskbar that owns the pill now (0: none). It may be gone (Explorer restarted).</param>
    /// <param name="wanted">The taskbar the pill sits on, or 0 for none.</param>
    /// <param name="isLifted">Whether a taskbar is in the shell's band now; false for a window that is gone.</param>
    public static nint? Next(nint current, nint wanted, Func<nint, bool> isLifted)
    {
        if (wanted == current) return null;
        if (current != 0 && isLifted(current)) return null;
        if (wanted != 0 && isLifted(wanted)) return null;
        return wanted;
    }
}
