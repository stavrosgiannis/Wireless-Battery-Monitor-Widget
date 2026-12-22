using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Providers.BatteryHub;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using Wireless_Battery_Monitor_Widget.Tests.Services;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public sealed class BatteryHubReaderTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeDeviceChanges _changes = new();
    private readonly FakeDeviceReaders _readers;
    private readonly DeviceReaderHost _host;
    private readonly BatteryHubReader _reader;
    private readonly List<ReaderEvent> _events = [];

    public BatteryHubReaderTests()
    {
        _readers = new(_temp.Path);
        _readers.AddBundled("2026.12.1.0");
        _host = new(_readers.Programs, _readers.Start, _time);
        _reader = new(_host, _changes, _time);
        _reader.Changed += (_, e) => _events.Add(e);
        _reader.StartWatching();
    }

    public void Dispose()
    {
        _reader.StopWatching();
        _host.Dispose();
        _temp.Dispose();
    }

    private Task<IReadOnlyList<WirelessDevice>> Read() => _reader.ReadAllAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Devices_come_with_kind_connection_level_and_extra_batteries()
    {
        _readers.Devices = """
            {"key":"a","name":"Arctis Nova Pro Wireless","kind":"headphones","connection":"station","percent":75,"charging":false,"dock":{"percent":100,"charging":null},"case":null},
            {"key":"b","name":"Buds","kind":"headphones","connection":"bluetooth","percent":60,"charging":false,"dock":null,"case":{"percent":40,"charging":true}},
            {"key":"c","name":"G502 X","kind":"mouse","connection":"cable","percent":9,"charging":true,"dock":null,"case":null},
            {"key":"d","name":"New thing","kind":"toaster","connection":"laser","percent":null,"charging":false,"dock":null,"case":null}
            """;

        Assert.Equal(
            [
                new WirelessDevice("a", "Arctis Nova Pro Wireless", DeviceKind.Headphones, ConnectionType.BaseStation, new BatteryState(75, false))
                {
                    ExtraBatteries = new([new(ExtraBatteryKind.ChargingSlot, new BatteryState(100, null))]),
                },
                new WirelessDevice("b", "Buds", DeviceKind.Headphones, ConnectionType.Bluetooth, new BatteryState(60, null))
                {
                    ExtraBatteries = new([new(ExtraBatteryKind.ChargingCase, new BatteryState(40, true))]),
                },
                new WirelessDevice("c", "G502 X", DeviceKind.Mouse, ConnectionType.UsbCable, new BatteryState(9, true)),
                new WirelessDevice("d", "New thing", DeviceKind.Unknown, ConnectionType.UsbReceiver, null),
            ],
            await Read());
    }

    [Fact]
    public async Task Reads_everything_once_a_minute_and_quickly_in_between()
    {
        for (int second = 0; second <= 70; second += 10)
        {
            await Read();
            _time.Advance(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(["rescan", "quick", "quick", "quick", "quick", "quick", "read", "quick"], _readers.Commands);
    }

    [Theory]
    [InlineData(@"\\?\HID#VID_046D&PID_C547&MI_02#9&2c17d50&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}")]
    [InlineData(@"\\?\BTHENUM#{0000110b-0000-1000-8000-00805f9b34fb}_LOCALMFG&0002#7&1#{6994ad04-93ef-11d0-a3cc-00a0c9223196}")]
    [InlineData(@"\\?\BTHLEDevice#{0000180f-0000-1000-8000-00805f9b34fb}_d2f3a1b4c5e6#9&1#{0000180f-0000-1000-8000-00805f9b34fb}")]
    public async Task A_usb_or_bluetooth_change_asks_for_a_new_search(string path)
    {
        await Read();
        _changes.Raise(path);

        Assert.Equal(BatteryHubReader.ChangeDelay, Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events)).Delay);
        await Read();
        await Read();
        Assert.Equal(["rescan", "rescan", "quick"], _readers.Commands);
    }

    [Fact]
    public async Task Other_devices_are_none_of_its_business()
    {
        await Read();
        _changes.Raise(@"\\?\USBSTOR#Disk&Ven_SanDisk#123#{53f56307-b6bf-11d0-94f2-00a0c91efb8b}");

        Assert.Empty(_events);
    }

    [Fact]
    public async Task A_bluetooth_change_during_a_read_comes_from_the_read_itself()
    {
        _readers.Reply = command =>
        {
            if (command != "info") _changes.Raise(@"\\?\BTHLEDevice#{0000180f-0000-1000-8000-00805f9b34fb}#x");
            return null;
        };
        await Read();

        Assert.Empty(_events);
    }

    [Fact]
    public async Task A_new_device_state_is_read_at_once()
    {
        await Read();
        Assert.Empty(_events); // the first program is no change
        _readers.AddDownload("2026.12.20.800");
        await _host.SwitchToNewestAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.Zero, Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events)).Delay);
    }

    [Fact]
    public async Task While_the_program_pauses_after_a_failure_the_last_devices_stay()
    {
        _readers.Devices = """{"key":"c","name":"G502 X","kind":"mouse","connection":"receiver","percent":9,"charging":false}""";
        await Read();
        _readers.Reply = _ => """{"error":"a driver failed"}""";
        await Assert.ThrowsAsync<IOException>(Read);

        Assert.Equal("G502 X", Assert.Single(await Read()).Name);
    }

    [Fact]
    public void Stops_watching()
    {
        Assert.True(_changes.IsWatched);
        _reader.StopWatching();
        Assert.False(_changes.IsWatched);
    }
}
