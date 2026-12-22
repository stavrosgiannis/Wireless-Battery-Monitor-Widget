using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public class HidPathTests
{
    private const string Receiver = @"\\?\HID#VID_046D&PID_C547&MI_02&Col02#9&2c17d50&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    [Fact]
    public void Reads_vendor_and_product_id_in_any_case()
    {
        foreach (string path in new[] { Receiver, Receiver.ToLowerInvariant() })
        {
            Assert.Equal((ushort)0x046D, HidPath.VendorId(path));
            Assert.Equal((ushort)0xC547, HidPath.ProductId(path));
        }
    }

    [Fact]
    public void Missing_ids_are_null()
    {
        Assert.Null(HidPath.VendorId(@"\\?\HID#something#else"));
        Assert.Null(HidPath.ProductId(@"\\?\HID#VID_046D#else"));
        Assert.Null(HidPath.ProductId(@"\\?\HID#VID_046D&PID_C5#else")); // too short
    }
}
