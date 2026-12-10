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

    [Theory]
    [InlineData(@"\\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02046d_PID&b023_REV&0011_d2f3a1b4c5e6&Col03#9&1a2b3c4d&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x046D, 0xB023)]
    [InlineData(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002046d_PID&b01e&Col01#8&12345678&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x046D, 0xB01E)]
    public void Reads_the_usb_ids_of_bluetooth_paths(string path, int vendorId, int productId)
    {
        Assert.Equal((ushort)vendorId, HidPath.VendorId(path));
        Assert.Equal((ushort)productId, HidPath.ProductId(path));
    }

    [Fact]
    public void A_bluetooth_sig_vendor_id_is_not_taken_for_a_usb_one() =>
        Assert.Null(HidPath.VendorId(@"\\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&01000a_PID&0001#x"));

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

public class LogitechBluetoothPathTests
{
    [Fact]
    public void Only_bluetooth_paths_count_as_bluetooth()
    {
        Assert.True(Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechDevices.IsBluetooth(
            @"\\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02046d_PID&b023&Col03#9&1a2b&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}"));
        Assert.False(Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechDevices.IsBluetooth(
            @"\\?\HID#VID_046D&PID_0AB5&MI_03&Col02#8&aaa&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}"));
    }
}
