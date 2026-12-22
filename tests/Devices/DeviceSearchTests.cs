using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public class DeviceSearchTests
{
    private static readonly DeviceFamily[] Families =
    [
        new("Logitech", "HID++ over LIGHTSPEED"),
        new("SteelSeries", "Arctis 7, Arctis Nova (5, 7, Pro)"),
        new("Notes about Sony", "Works like the others"),
        new("Sony", "DualSense, DualShock 4"),
        new("Turtle Beach", "Not from sony"),
    ];

    [Theory]
    [InlineData("arctis nova pro", "SteelSeries")]
    [InlineData("nova  ARCTIS", "SteelSeries")] // words in any order
    [InlineData("G502", "Logitech")] // a series the list does not name
    [InlineData("Logitech MX Master", "Logitech")]
    [InlineData("dualsense", "Sony")]
    public void Finds_the_family_that_has_every_word(string query, string family) =>
        Assert.Equal(family, Assert.Single(DeviceSearch.Find(Families, query)).Name);

    [Fact]
    public void Families_with_the_word_in_their_name_come_first() =>
        Assert.Equal(["Notes about Sony", "Sony", "Turtle Beach"], DeviceSearch.Find(Families, "sony").Select(f => f.Name));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Arctis toaster")]
    public void No_match_is_empty(string query) => Assert.Empty(DeviceSearch.Find(Families, query));
}
