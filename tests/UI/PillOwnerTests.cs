using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class PillOwnerTests
{
    private const nint Primary = 100;
    private const nint Secondary = 200;

    private static Func<nint, bool> Lifted(params nint[] taskbars) => taskbars.Contains;

    [Fact]
    public void The_taskbar_the_pill_sits_on_becomes_its_owner()
    {
        Assert.Equal(Primary, PillOwner.Next(current: 0, wanted: Primary, Lifted()));
    }

    [Fact]
    public void Nothing_changes_while_the_owner_is_already_right()
    {
        Assert.Null(PillOwner.Next(current: Primary, wanted: Primary, Lifted()));
        Assert.Null(PillOwner.Next(current: 0, wanted: 0, Lifted()));
    }

    [Fact]
    public void Moving_to_another_taskbar_changes_the_owner()
    {
        Assert.Equal(Secondary, PillOwner.Next(current: Primary, wanted: Secondary, Lifted()));
    }

    [Fact]
    public void Without_always_on_top_the_owner_is_released()
    {
        Assert.Equal((nint)0, PillOwner.Next(current: Primary, wanted: 0, Lifted()));
    }

    [Fact]
    public void Waits_while_the_owner_is_lifted_by_an_open_Start_menu()
    {
        Assert.Null(PillOwner.Next(current: Primary, wanted: Secondary, Lifted(Primary)));
        Assert.Null(PillOwner.Next(current: Primary, wanted: 0, Lifted(Primary)));
    }

    [Fact]
    public void Waits_while_the_new_taskbar_is_lifted()
    {
        Assert.Null(PillOwner.Next(current: Primary, wanted: Secondary, Lifted(Secondary)));
        Assert.Null(PillOwner.Next(current: 0, wanted: Primary, Lifted(Primary)));
    }

    [Fact]
    public void A_taskbar_that_is_gone_is_replaced_by_the_new_one()
    {
        // After an Explorer restart the old handle reads as not lifted (it is no window any more).
        const nint restarted = 300;
        Assert.Equal(restarted, PillOwner.Next(current: Primary, wanted: restarted, Lifted()));
    }

    [Fact]
    public void Asks_about_no_window_it_does_not_need()
    {
        var asked = new List<nint>();
        PillOwner.Next(current: 0, wanted: Primary, h => { asked.Add(h); return false; });
        PillOwner.Next(current: Primary, wanted: Primary, h => { asked.Add(h); return false; });
        Assert.Equal([Primary], asked);
    }
}
