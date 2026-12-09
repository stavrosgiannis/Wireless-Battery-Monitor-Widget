using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class TaskbarFreeSpaceTests
{
    private static PixelRange R(int left, int right) => new(left, right);

    [Fact]
    public void Empty_taskbar_is_one_free_range()
    {
        Assert.Equal([R(0, 100)], TaskbarFreeSpace.Free(0, 100, [], 4));
    }

    [Fact]
    public void Button_splits_the_taskbar_keeping_the_margin()
    {
        Assert.Equal([R(0, 10), R(20, 100)], TaskbarFreeSpace.Free(0, 100, [R(10, 20)], 0));
        Assert.Equal([R(0, 6), R(24, 100)], TaskbarFreeSpace.Free(0, 100, [R(10, 20)], 4));
    }

    [Fact]
    public void Buttons_closer_than_two_margins_merge()
    {
        // 20..26 is a 6 px gap, less than 2 × 4: no free range between them.
        Assert.Equal([R(0, 6), R(34, 100)], TaskbarFreeSpace.Free(0, 100, [R(10, 20), R(26, 30)], 4));
    }

    [Fact]
    public void Overlapping_and_unsorted_buttons()
    {
        Assert.Equal([R(0, 10), R(40, 60), R(70, 100)],
            TaskbarFreeSpace.Free(0, 100, [R(60, 70), R(10, 30), R(20, 40)], 0));
    }

    [Fact]
    public void Buttons_outside_the_taskbar_are_clipped_or_ignored()
    {
        Assert.Equal([R(5, 100)], TaskbarFreeSpace.Free(0, 100, [R(-10, 5)], 0));
        Assert.Equal([R(0, 100)], TaskbarFreeSpace.Free(0, 100, [R(120, 130)], 0));
    }

    [Fact]
    public void Full_taskbar_has_no_free_range()
    {
        Assert.Empty(TaskbarFreeSpace.Free(0, 100, [R(0, 100)], 0));
    }

    [Fact]
    public void Taskbar_not_starting_at_zero()
    {
        Assert.Equal([R(1920, 2000), R(2100, 3840)], TaskbarFreeSpace.Free(1920, 3840, [R(2000, 2100)], 0));
    }

    [Theory]
    [InlineData(50, 50)]
    [InlineData(95, 90)]  // pushed back inside
    [InlineData(-5, 0)]
    public void NearestLeft_in_one_range(int desired, int expected)
    {
        Assert.Equal(expected, TaskbarFreeSpace.NearestLeft(desired, 10, [R(0, 100)]));
    }

    [Fact]
    public void NearestLeft_is_null_when_nothing_is_wide_enough()
    {
        Assert.Null(TaskbarFreeSpace.NearestLeft(0, 101, [R(0, 100)]));
        Assert.Null(TaskbarFreeSpace.NearestLeft(0, 10, []));
        Assert.Null(TaskbarFreeSpace.NearestLeft(0, 30, [R(0, 20), R(40, 60)]));
    }

    [Fact]
    public void NearestLeft_fits_an_exact_gap()
    {
        Assert.Equal(40, TaskbarFreeSpace.NearestLeft(0, 20, [R(0, 10), R(40, 60)]));
    }

    [Fact]
    public void NearestLeft_picks_the_closest_range()
    {
        Assert.Equal(10, TaskbarFreeSpace.NearestLeft(30, 10, [R(0, 20), R(60, 100)]));
        Assert.Equal(60, TaskbarFreeSpace.NearestLeft(45, 10, [R(0, 20), R(60, 100)]));
    }

    [Fact]
    public void NearestLeft_tie_goes_to_the_first_range()
    {
        Assert.Equal(20, TaskbarFreeSpace.NearestLeft(40, 10, [R(0, 30), R(60, 100)]));
    }
}
