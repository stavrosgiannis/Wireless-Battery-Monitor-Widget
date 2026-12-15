using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class TaskbarPillPositionTests
{
    [Fact]
    public void Anchors_to_the_nearer_edge()
    {
        Assert.Equal(new TaskbarPillPosition(TaskbarEdge.Left, 100, "m"),
            TaskbarPillPosition.FromWindowLeft(100, 50, 0, 1000, 1.0, "m"));
        Assert.Equal(new TaskbarPillPosition(TaskbarEdge.Right, 100, null),
            TaskbarPillPosition.FromWindowLeft(800, 100, 0, 1000, 1.0, null));
    }

    [Fact]
    public void Equal_distance_anchors_left()
    {
        Assert.Equal(TaskbarEdge.Left, TaskbarPillPosition.FromWindowLeft(450, 100, 0, 1000, 1.0, null).Anchor);
    }

    [Fact]
    public void Offset_is_stored_in_DIPs()
    {
        var position = TaskbarPillPosition.FromWindowLeft(150, 50, 0, 2000, 1.5, null);
        Assert.Equal(100, position.OffsetDip);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void Round_trip_keeps_the_window_where_it_was(double scale)
    {
        foreach (int left in new[] { 0, 37, 300, 1650, 1800 })
        {
            var position = TaskbarPillPosition.FromWindowLeft(left, 120, 0, 1920, scale, null);
            Assert.Equal(left, position.ToWindowLeft(0, 1920, 120, scale));
        }
    }

    [Fact]
    public void Right_anchor_keeps_its_distance_on_a_wider_taskbar()
    {
        var position = new TaskbarPillPosition(TaskbarEdge.Right, 200);
        Assert.Equal(2560 - 200 - 100, position.ToWindowLeft(0, 2560, 100, 1.0));
    }

    [Fact]
    public void Wider_pill_grows_away_from_the_anchor()
    {
        var position = new TaskbarPillPosition(TaskbarEdge.Right, 50);
        Assert.Equal(850, position.ToWindowLeft(0, 1000, 100, 1.0));
        Assert.Equal(750, position.ToWindowLeft(0, 1000, 200, 1.0));
    }

    [Fact]
    public void Window_is_kept_inside_the_taskbar()
    {
        Assert.Equal(900, new TaskbarPillPosition(TaskbarEdge.Left, 5000).ToWindowLeft(0, 1000, 100, 1.0));
        Assert.Equal(0, new TaskbarPillPosition(TaskbarEdge.Right, 5000).ToWindowLeft(0, 1000, 100, 1.0));
    }

    [Fact]
    public void Pill_wider_than_the_taskbar_starts_at_its_left_edge()
    {
        Assert.Equal(1920, TaskbarPillPosition.ClampLeft(2000, 1920, 2020, 300));
    }

    [Fact]
    public void Works_on_a_secondary_taskbar_with_an_offset_origin()
    {
        var position = TaskbarPillPosition.FromWindowLeft(-1500, 100, -1920, 0, 1.0, "left-monitor");
        Assert.Equal(new TaskbarPillPosition(TaskbarEdge.Left, 420, "left-monitor"), position);
        Assert.Equal(-1500, position.ToWindowLeft(-1920, 0, 100, 1.0));
    }
}
