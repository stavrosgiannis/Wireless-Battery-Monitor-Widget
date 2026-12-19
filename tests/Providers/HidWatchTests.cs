using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// The pure parts of the configuration manager based HID listing and arrival watch: the native calls themselves
/// only run on Windows (CI's Windows job runs these tests too, without calling them).
/// </summary>
public class HidWatchTests
{
    private const string SteelSeries = @"\\?\HID#VID_1038&PID_12E0&MI_04&Col02#9&2c17d50&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Logitech = @"\\?\HID#VID_046D&PID_C547&MI_02&Col02#9&2c17d50&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private static readonly HidDeviceFilter SteelSeriesFilter = new(0x1038, 0xFFC0, 0x0001);
    private static readonly HidDeviceFilter OneProduct = new(0x1038, 0xFFC0, 0x0001, 0x12E5);

    [Fact]
    public void Splits_the_interface_list()
    {
        Assert.Equal(["a", "bc"], HidInterfaces.SplitMultiString("a\0bc\0\0"));
        Assert.Equal(["a"], HidInterfaces.SplitMultiString("a\0\0rest"));
        Assert.Equal(["a"], HidInterfaces.SplitMultiString("a"));
        Assert.Empty(HidInterfaces.SplitMultiString("\0"));
        Assert.Empty(HidInterfaces.SplitMultiString(""));
    }

    [Fact]
    public void Notify_filter_has_the_native_layout()
    {
        // CM_NOTIFY_FILTER: four DWORDs, then a union whose largest member is WCHAR InstanceId[200].
        Assert.Equal(416, Unsafe.SizeOf<HidClassNotification.CmNotifyFilter>());
        Assert.Equal(16, (int)Marshal.OffsetOf<HidClassNotification.CmNotifyFilter>(nameof(HidClassNotification.CmNotifyFilter.ClassGuid)));
    }

    [Fact]
    public void Matches_on_ids_and_usage()
    {
        Assert.True(HidDeviceWatcher.Matches([SteelSeriesFilter], SteelSeries, (0xFFC0, 0x0001)));
        Assert.False(HidDeviceWatcher.Matches([SteelSeriesFilter], SteelSeries, (0xFF00, 0x0001)));
        Assert.False(HidDeviceWatcher.Matches([SteelSeriesFilter], Logitech, (0xFFC0, 0x0001)));
        Assert.False(HidDeviceWatcher.Matches([OneProduct], SteelSeries, (0xFFC0, 0x0001)));
    }

    [Fact]
    public void An_unknown_usage_matches_on_the_ids_alone()
    {
        Assert.True(HidDeviceWatcher.Matches([SteelSeriesFilter], SteelSeries, null));
        Assert.False(HidDeviceWatcher.Matches([SteelSeriesFilter], Logitech, null));
    }

    [Fact]
    public void Any_filter_can_match()
    {
        var logitechFilter = new HidDeviceFilter(0x046D, 0xFF00, 0x0002);
        Assert.True(HidDeviceWatcher.Matches([SteelSeriesFilter, logitechFilter], Logitech, (0xFF00, 0x0002)));
    }

    [Fact]
    public void Reports_matching_changes_until_disposed()
    {
        var changes = new List<HidDeviceChange>();
        var watcher = new HidDeviceWatcher(SteelSeriesFilter);
        watcher.Changed += (_, change) => changes.Add(change);

        watcher.OnChange(SteelSeries, arrived: true, (0xFFC0, 0x0001));
        watcher.OnChange(SteelSeries, arrived: true, (0xFF00, 0x0001)); // another collection of the device
        watcher.OnChange(Logitech, arrived: true, (0xFFC0, 0x0001));    // another vendor
        watcher.OnChange(SteelSeries, arrived: false, null);              // gone, usage no longer readable
        watcher.Dispose();
        watcher.OnChange(SteelSeries, arrived: true, (0xFFC0, 0x0001));

        Assert.Equal([new HidDeviceChange(SteelSeries, true), new HidDeviceChange(SteelSeries, false)], changes);
    }

    [Fact]
    public void A_failing_handler_does_not_escape()
    {
        var watcher = new HidDeviceWatcher(SteelSeriesFilter);
        watcher.Changed += (_, _) => throw new InvalidOperationException("handler");

        watcher.OnChange(SteelSeries, arrived: true, (0xFFC0, 0x0001));
    }
}
