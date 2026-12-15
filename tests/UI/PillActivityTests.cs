using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class PillActivityTests
{
    private static PillActivity Shown(bool hideOnHover = false, bool isHoverHidden = false) =>
        new(IsSystemActive: true, HasContent: true, IsVisible: true, hideOnHover, isHoverHidden);

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void System_is_active_only_unlocked_with_the_display_on(bool locked, bool displayOff, bool expected)
    {
        Assert.Equal(expected, new SystemActivity(locked, displayOff).IsActive);
    }

    [Fact]
    public void Starts_active()
    {
        Assert.True(default(SystemActivity).IsActive);
    }

    [Fact]
    public void Shown_pill_places_and_pulses()
    {
        var activity = Shown();
        Assert.True(activity.RunsPlacement);
        Assert.True(activity.PlaysPulse);
        Assert.False(activity.PollsHover);
    }

    [Fact]
    public void Nothing_runs_while_nobody_sees_the_screen()
    {
        var activity = Shown(hideOnHover: true, isHoverHidden: true) with { IsSystemActive = false };
        Assert.False(activity.RunsPlacement);
        Assert.False(activity.PollsHover);
        Assert.False(activity.PlaysPulse);
    }

    [Fact]
    public void Placement_pauses_without_content()
    {
        Assert.False((Shown() with { HasContent = false, IsVisible = false }).RunsPlacement);
    }

    [Fact]
    public void Placement_keeps_running_while_hidden_for_a_full_screen_app()
    {
        // Only the tick notices the full-screen app ending (e.g. F11 in the same window).
        var hidden = Shown() with { IsVisible = false };
        Assert.True(hidden.RunsPlacement);
        Assert.False(hidden.PlaysPulse);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]  // the pill hears the cursor coming itself
    [InlineData(true, true, true)]    // hidden for the cursor: only polling notices it leaving
    public void Hover_is_polled_only_while_hidden_for_the_cursor(bool hideOnHover, bool isHoverHidden, bool expected)
    {
        var activity = Shown(hideOnHover, isHoverHidden) with { IsVisible = !isHoverHidden };
        Assert.Equal(expected, activity.PollsHover);
    }

    [Fact]
    public void Hover_poll_continues_after_the_content_went()
    {
        // Still hidden for the cursor: the poll brings the pill back once the cursor left.
        var activity = Shown(hideOnHover: true, isHoverHidden: true) with { HasContent = false, IsVisible = false };
        Assert.True(activity.PollsHover);
    }

    [Fact]
    public void Pulse_is_bounded()
    {
        Assert.InRange(PillActivity.PulseCycles, 1, 10);
        Assert.True(PillActivity.PulseBurstInterval >= TimeSpan.FromSeconds(30));
    }
}
