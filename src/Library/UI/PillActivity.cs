namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// Which of the pill's recurring work may run now (no WinUI here, so it is unit-tested). Everything
/// recurring stops while nobody can see the screen (session locked, display off): the placement tick
/// with its button scans, the hover poll and the low-battery pulse each wake the CPU or the compositor
/// for nothing then. On top of that:
/// <list type="bullet">
/// <item>Placement (750 ms tick, button scans every ~10 s, scans after foreground changes) only runs
/// while the pill has content. Content only appears through a render (devices or settings changed),
/// which measures and places the pill itself and starts the tick again.</item>
/// <item>The hover poll only runs while the pill stepped aside for the cursor: hidden, it hears no
/// pointer, so only polling notices the cursor leaving. The cursor coming is noticed by the pill's own
/// pointer events, with the placement tick as a fallback.</item>
/// <item>The pulse only plays while the pill is shown, in short bursts (<see cref="PulseCycles"/> pulses
/// every <see cref="PulseBurstInterval"/>) instead of forever, so the compositor can rest in between.</item>
/// </list>
/// </summary>
/// <param name="IsSystemActive">The session is unlocked and the display on.</param>
/// <param name="HasContent">At least one device (or ghost) is in the pill.</param>
/// <param name="IsVisible">The pill's window is shown (not hidden for a full-screen app, no room, hover).</param>
/// <param name="HideOnHover">The "hide on hover" option is on.</param>
/// <param name="IsHoverHidden">The pill is hidden because the cursor is over its spot.</param>
internal readonly record struct PillActivity(
    bool IsSystemActive, bool HasContent, bool IsVisible, bool HideOnHover, bool IsHoverHidden)
{
    /// <summary>Pulses per burst of a low device (each 1 → 0.35 → 1).</summary>
    public const int PulseCycles = 3;

    /// <summary>A low device pulses again this long after its last burst began.</summary>
    public static readonly TimeSpan PulseBurstInterval = TimeSpan.FromMinutes(1);

    /// <summary>The placement tick, button scans and scans after foreground changes.</summary>
    public bool RunsPlacement => IsSystemActive && HasContent;

    /// <summary>The 100 ms cursor poll that brings the pill back once the cursor left its spot.</summary>
    public bool PollsHover => IsSystemActive && HideOnHover && IsHoverHidden;

    /// <summary>Pulse bursts of low devices.</summary>
    public bool PlaysPulse => IsSystemActive && IsVisible;
}
