using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class HidPathTests
{
    private const string Receiver = @"\\?\HID#VID_046D&PID_C547&MI_02&Col02#9&2c17d50&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    [Fact]
    public void Reads_vendor_and_product_id()
    {
        Assert.Equal((ushort)0x046D, HidPath.VendorId(Receiver));
        Assert.Equal((ushort)0xC547, HidPath.ProductId(Receiver));
    }

    [Fact]
    public void Ids_are_case_insensitive()
    {
        string lower = Receiver.ToLowerInvariant();
        Assert.Equal((ushort)0x046D, HidPath.VendorId(lower));
        Assert.Equal((ushort)0xC547, HidPath.ProductId(lower));
    }

    [Fact]
    public void Missing_ids_are_null()
    {
        Assert.Null(HidPath.VendorId(@"\\?\HID#something#else"));
        Assert.Null(HidPath.ProductId(@"\\?\HID#VID_046D#else"));
        Assert.Null(HidPath.ProductId(@"\\?\HID#VID_046D&PID_C5#else")); // too short
    }

    [Fact]
    public void Filter_without_products_matches_every_product_of_the_vendor()
    {
        var filter = new HidDeviceFilter(0x046D, 0xFF00, 0x0002);
        Assert.True(filter.Matches(Receiver));
        Assert.True(filter.Matches(@"\\?\HID#VID_046D#no-product"));
        Assert.False(filter.Matches(@"\\?\HID#VID_1038&PID_12E0#x"));
    }

    [Fact]
    public void Filter_with_products_matches_only_those()
    {
        var filter = new HidDeviceFilter(0x1038, 0xFFC0, 0x0001, 0x12E0, 0x12E5);
        Assert.True(filter.Matches(@"\\?\HID#VID_1038&PID_12E5&MI_04#x"));
        Assert.False(filter.Matches(@"\\?\HID#VID_1038&PID_12E1&MI_04#x"));
        Assert.False(filter.Matches(@"\\?\HID#VID_1038#x"));
        Assert.False(filter.Matches(@"\\?\HID#VID_046D&PID_12E0#x"));
    }
}
