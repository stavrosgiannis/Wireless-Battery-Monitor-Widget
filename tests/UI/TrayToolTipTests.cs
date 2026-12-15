using Wireless_Battery_Monitor_Widget.UI;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class TrayToolTipTests
{
    /// <summary>Stands in for Strings.Get: the key in brackets, so the test sees which string was used.</summary>
    private static string Text(string key) => $"<{key}>";

    [Fact]
    public void One_line_per_device_with_a_level()
    {
        string tip = TrayToolTip.Build(
            [Device("a", 80, name: "G502 X PLUS"), Device("b", 15, charging: null, name: "Arctis Nova Pro")], Text);
        Assert.Equal("G502 X PLUS: 80 %\nArctis Nova Pro: 15 %", tip);
    }

    [Fact]
    public void Charging_devices_say_so()
    {
        string tip = TrayToolTip.Build([Device("a", 42, charging: true, name: "Mouse")], Text);
        Assert.Equal("Mouse: 42 % <TrayToolTipCharging>", tip);
    }

    [Fact]
    public void Devices_without_a_level_are_left_out()
    {
        string tip = TrayToolTip.Build([Device("a", percent: null, name: "Headset"), Device("b", 60, name: "Mouse")], Text);
        Assert.Equal("Mouse: 60 %", tip);
    }

    [Fact]
    public void Without_any_level_it_shows_the_app_name_and_no_devices()
    {
        Assert.Equal("<AppDisplayName>\n<TrayToolTipNone>", TrayToolTip.Build([], Text));
        Assert.Equal("<AppDisplayName>\n<TrayToolTipNone>", TrayToolTip.Build([Device("a", percent: null)], Text));
    }
}
