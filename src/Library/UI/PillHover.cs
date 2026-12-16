namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// "Beim Darüberfahren ausblenden": whether the pill steps aside for the cursor now (no WinUI here, so it is
/// unit-tested). With the tray icon gone, the pill's clicks and context menu are the way into the app, so
/// holding Ctrl keeps it (or brings it back) under the cursor, and it never hides while its menu is open.
/// </summary>
internal static class PillHover
{
    /// <param name="isCursorOver">The cursor is over the pill's spot.</param>
    /// <param name="isControlDown">A Ctrl key is held.</param>
    /// <param name="isMenuOpen">The pill's context menu is open.</param>
    public static bool StepsAside(bool isCursorOver, bool isControlDown, bool isMenuOpen) =>
        isCursorOver && !isControlDown && !isMenuOpen;
}
