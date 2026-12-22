using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Core;

public class BatteryMonitorTests
{
    private static (BatteryMonitor Monitor, List<IReadOnlyList<WirelessDevice>> Events) Create(params FakeProvider[] providers)
    {
        var monitor = new BatteryMonitor(providers);
        var events = new List<IReadOnlyList<WirelessDevice>>();
        monitor.DevicesChanged += (_, devices) => events.Add(devices);
        return (monitor, events);
    }

    [Fact]
    public void Sorts_by_kind_then_name_with_unknown_last()
    {
        var provider = new FakeProvider();
        var (monitor, _) = Create(provider);
        provider.Set(
            Device("1", kind: DeviceKind.Headphones, name: "B"),
            Device("2", kind: DeviceKind.Unknown, name: "A"),
            Device("3", kind: DeviceKind.Mouse, name: "z"),
            Device("4", kind: DeviceKind.Keyboard, name: "K"),
            Device("5", kind: DeviceKind.Mouse, name: "a"),
            Device("6", kind: DeviceKind.Phone, name: "P"),
            Device("7", kind: DeviceKind.Gamepad, name: "G"));

        Assert.Equal(["5", "3", "4", "1", "7", "6", "2"], monitor.Devices.Select(d => d.Id));
    }

    [Fact]
    public void Same_id_from_two_providers_shows_once_first_provider_wins()
    {
        var first = new FakeProvider("first");
        var second = new FakeProvider("second");
        var (monitor, _) = Create(first, second);
        first.Set(Device("ID", name: "from first"));
        second.Set(Device("id", name: "from second"));

        Assert.Equal("from first", Assert.Single(monitor.Devices).Name);
    }

    [Fact]
    public void Merges_devices_of_all_providers()
    {
        var a = new FakeProvider("a");
        var b = new FakeProvider("b");
        var (monitor, events) = Create(a, b);
        a.Set(Device("1"));
        b.Set(Device("2"));

        Assert.Equal(2, monitor.Devices.Count);
        Assert.Equal(2, events.Count);
        Assert.Equal(2, events[^1].Count);
    }

    [Fact]
    public void Raises_only_when_the_merged_list_changes()
    {
        var a = new FakeProvider("a");
        var b = new FakeProvider("b");
        var (_, events) = Create(a, b);

        a.Set(Device("1", 50));
        a.Set(Device("1", 50));     // same values again
        b.Set(Device("1", 10));     // duplicate hidden by the merge
        Assert.Single(events);

        a.Set(Device("1", 49));
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void Device_going_away_is_a_change()
    {
        var provider = new FakeProvider();
        var (monitor, events) = Create(provider);
        provider.Set(Device("1"), Device("2"));
        provider.Set(Device("1"));
        Assert.Equal(2, events.Count);
        Assert.Single(monitor.Devices);
    }

    [Fact]
    public async Task RefreshNow_refreshes_every_provider_and_sets_LastUpdated()
    {
        var a = new FakeProvider("a");
        var b = new FakeProvider("b");
        var (monitor, _) = Create(a, b);
        Assert.Null(monitor.LastUpdated);

        await monitor.RefreshNowAsync();

        Assert.Equal(1, a.RefreshCount);
        Assert.Equal(1, b.RefreshCount);
        Assert.NotNull(monitor.LastUpdated);
    }

    [Fact]
    public void Start_starts_every_provider_and_Providers_lists_them()
    {
        var a = new FakeProvider("a");
        var b = new FakeProvider("b");
        var (monitor, _) = Create(a, b);
        monitor.Start();

        Assert.Equal(1, a.StartCount);
        Assert.Equal(1, b.StartCount);
        Assert.Equal(["a", "b"], monitor.Providers.Select(p => p.Id));
    }

    [Fact]
    public void Dispose_stops_listening()
    {
        var provider = new FakeProvider();
        var (monitor, events) = Create(provider);
        monitor.Dispose();
        provider.Set(Device("1"));
        Assert.Empty(events);
        Assert.Empty(monitor.Devices);
    }

    // ---- one physical device seen over Bluetooth and over its receiver ----

    private static WirelessDevice Bluetooth(string id, string name, DeviceKind kind = DeviceKind.Headphones, int? percent = 70) =>
        new(id, name, kind, ConnectionType.Bluetooth, percent is { } p ? new BatteryState(p, null) : null);

    [Fact]
    public void Same_device_over_bluetooth_and_vendor_protocol_shows_once_with_charging_state()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt", "Arctis Nova Pro Wireless"));
        vendor.Set(Device("hid", percent: 75, charging: true, kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"));

        var device = Assert.Single(monitor.Devices);
        Assert.Equal("hid", device.Id);
        Assert.Equal(new BatteryState(75, true), device.Battery);
    }

    [Fact]
    public void Names_match_ignoring_the_brand_in_front()
    {
        var provider = new FakeProvider();
        var (monitor, _) = Create(provider);
        provider.Set(Bluetooth("bt", "Arctis Nova Pro Wireless"), Bluetooth("bt2", "Nova Pro Wireless"),
            Device("hid", kind: DeviceKind.Headphones, name: "SteelSeries Arctis Nova Pro Wireless"));

        Assert.Equal(["bt2", "hid"], monitor.Devices.Select(d => d.Id).Order());
    }

    [Fact]
    public void Names_match_ignoring_case_spaces_and_punctuation()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt", "ARCTIS NOVA PRO-WIRELESS"));
        vendor.Set(Device("hid", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"));

        Assert.Equal("hid", Assert.Single(monitor.Devices).Id);
    }

    [Fact]
    public void Reading_with_a_level_wins_over_one_without()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt", "MX Master 3S", DeviceKind.Mouse));
        vendor.Set(Device("hid", percent: null, name: "MX Master 3S"));

        Assert.Equal("bt", Assert.Single(monitor.Devices).Id);
    }

    [Fact]
    public void Equal_information_keeps_the_receivers_reading()
    {
        var provider = new FakeProvider();
        var (monitor, _) = Create(provider);
        provider.Set(Bluetooth("bt", "Buds", percent: null), Device("hid", percent: null, kind: DeviceKind.Headphones, name: "Buds"));

        Assert.Equal("hid", Assert.Single(monitor.Devices).Id);
    }

    [Fact]
    public void Different_kind_or_name_is_not_merged()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt1", "G502 X", DeviceKind.Headphones), Bluetooth("bt2", "G502"));
        vendor.Set(Device("hid", name: "G502 X"));

        Assert.Equal(3, monitor.Devices.Count);
    }

    [Fact]
    public void Two_identical_devices_of_one_connection_both_stay()
    {
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(vendor);
        vendor.Set(Device("base1", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"),
            Device("base2", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"));

        Assert.Equal(2, monitor.Devices.Count);
    }

    [Fact]
    public void Two_identical_headsets_on_bases_and_one_over_bluetooth_drop_only_the_bluetooth_one()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt", "Arctis Nova Pro Wireless"));
        vendor.Set(Device("base1", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"),
            Device("base2", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"));

        Assert.Equal(["base1", "base2"], monitor.Devices.Select(d => d.Id).Order());
    }

    [Fact]
    public void Unknown_kind_is_never_merged()
    {
        var provider = new FakeProvider();
        var (monitor, _) = Create(provider);
        provider.Set(Bluetooth("1", "Thing", DeviceKind.Unknown), Device("2", kind: DeviceKind.Unknown, name: "Thing"));

        Assert.Equal(2, monitor.Devices.Count);
    }

    [Fact]
    public void When_the_vendor_device_goes_the_bluetooth_one_comes_back()
    {
        var bluetooth = new FakeProvider("bluetooth");
        var vendor = new FakeProvider("vendor");
        var (monitor, _) = Create(bluetooth, vendor);
        bluetooth.Set(Bluetooth("bt", "Arctis Nova Pro Wireless"));
        vendor.Set(Device("hid", kind: DeviceKind.Headphones, name: "Arctis Nova Pro Wireless"));
        vendor.Set();

        Assert.Equal("bt", Assert.Single(monitor.Devices).Id);
    }
}
