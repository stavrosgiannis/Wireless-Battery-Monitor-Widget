using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class PillHoverTests
{
    [Fact]
    public void Steps_aside_for_the_cursor()
    {
        Assert.True(PillHover.StepsAside(isCursorOver: true, isControlDown: false, isMenuOpen: false));
    }

    [Fact]
    public void Stays_when_the_cursor_is_elsewhere()
    {
        Assert.False(PillHover.StepsAside(isCursorOver: false, isControlDown: false, isMenuOpen: false));
    }

    [Fact]
    public void Holding_Ctrl_keeps_it_under_the_cursor_so_it_can_be_clicked()
    {
        Assert.False(PillHover.StepsAside(isCursorOver: true, isControlDown: true, isMenuOpen: false));
    }

    [Fact]
    public void Never_hides_while_its_menu_is_open()
    {
        Assert.False(PillHover.StepsAside(isCursorOver: true, isControlDown: false, isMenuOpen: true));
    }
}
