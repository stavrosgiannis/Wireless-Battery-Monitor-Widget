using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class BatteryLevelsTests
{
    [Fact]
    public void Default_is_low_at_20_and_critical_at_10()
    {
        var levels = BatteryLevels.Default;
        Assert.Equal(20, levels.Low);
        Assert.Equal(10, levels.Critical);
        Assert.True(levels.IsLow(20));
        Assert.False(levels.IsLow(21));
        Assert.True(levels.IsCritical(10));
        Assert.False(levels.IsCritical(11));
    }

    [Theory]
    [InlineData(5, 5)]   // never below 5
    [InlineData(9, 5)]
    [InlineData(11, 5)]
    [InlineData(12, 6)]
    [InlineData(50, 25)]
    [InlineData(95, 47)]
    public void Critical_is_half_the_threshold_but_at_least_5(int low, int critical)
    {
        Assert.Equal(critical, new BatteryLevels(low).Critical);
    }

    [Fact]
    public void Zero_percent_is_low_and_critical()
    {
        Assert.True(BatteryLevels.Default.IsLow(0));
        Assert.True(BatteryLevels.Default.IsCritical(0));
    }
}
