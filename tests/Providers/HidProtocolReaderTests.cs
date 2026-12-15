using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.HyperX;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>The shared table-driven reader, run against <see cref="FakeHidTransport"/> with the Nova Pro protocol.</summary>
public class HidProtocolReaderTests
{
    private const ushort UsagePage = 0xFFC0;
    private const ushort Usage = 0x0001;
    private const string Base1 = @"\\?\HID#VID_1038&PID_12E0&MI_04#7&aaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Base2 = @"\\?\HID#VID_1038&PID_12E5&MI_04#7&bbb&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private readonly FakeHidTransport _transport = new();
    private readonly FakeTimeProvider _time = new();
    private readonly List<ReaderEvent> _events = [];

    private HidProtocolReader CreateReader()
    {
        var reader = new HidProtocolReader(new ProviderInfo("test", "Test", ProviderCapabilities.None),
            SteelSeriesDevices.Table, SteelSeriesDevices.Protocols, _transport, TimeSpan.FromSeconds(30), time: _time);
        reader.Changed += (_, e) => _events.Add(e);
        return reader;
    }

    private static byte[] Status(byte level = 8, byte spare = 0, byte state = 0x08)
    {
        var r = new byte[64];
        r[0] = 0x06;
        r[1] = 0xB0;
        r[6] = level;
        r[7] = spare;
        r[15] = state;
        return r;
    }

    private FakeHidCollection Station(string path, byte[] status)
    {
        var station = _transport.Add(path, UsagePage, Usage);
        station.Answer = request => request is [0x06, 0xB0, ..] ? [status] : [];
        return station;
    }

    private static Task<IReadOnlyList<WirelessDevice>> Read(HidProtocolReader reader) => reader.ReadAllAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Reads_every_station_with_the_name_from_the_table()
    {
        Station(Base1, Status(level: 6, state: 0x02));
        Station(Base2, Status(level: 8));
        var devices = await Read(CreateReader());

        Assert.Equal(2, devices.Count);
        var first = devices.Single(d => d.Id == Base1);
        Assert.Equal("Arctis Nova Pro Wireless", first.Name);
        Assert.Equal(DeviceKind.Headphones, first.Kind);
        Assert.Equal(new BatteryState(75, true), first.Battery);
    }

    [Fact]
    public async Task Sends_the_protocols_status_request_and_closes_the_connection()
    {
        var station = Station(Base1, Status());
        await Read(CreateReader());

        Assert.Equal([0x06, 0xB0], Assert.Single(station.Requests));
        Assert.Equal(0, station.OpenConnections);
    }

    [Fact]
    public async Task Ignores_other_reports_before_the_status_reply()
    {
        var station = _transport.Add(Base1, UsagePage, Usage);
        station.Answer = _ => [[0x06, 0xB7, 0x04], [0x07, 0x00], Status(level: 4)];
        var device = Assert.Single(await Read(CreateReader()));
        Assert.Equal(50, device.Battery?.Percent);
    }

    [Fact]
    public async Task Offline_headset_is_not_listed()
    {
        Station(Base1, Status(state: 0x01));
        Assert.Empty(await Read(CreateReader()));
    }

    [Fact]
    public async Task Products_outside_the_table_are_not_touched()
    {
        var other = Station(@"\\?\HID#VID_1038&PID_FFFF&MI_04#7&ccc&0&0000#{x}", Status());
        var otherVendor = Station(@"\\?\HID#VID_046D&PID_12E0&MI_04#7&ddd&0&0000#{x}", Status());
        var otherCollection = _transport.Add(@"\\?\HID#VID_1038&PID_12E0&MI_03#7&eee&0&0000#{x}", 0xFF00, Usage);

        Assert.Empty(await Read(CreateReader()));
        Assert.Empty(other.Requests);
        Assert.Empty(otherVendor.Requests);
        Assert.Empty(otherCollection.Requests);
    }

    [Fact]
    public async Task No_reply_in_time_skips_the_device_without_failing()
    {
        _transport.Add(Base1, UsagePage, Usage); // never answers
        var read = Read(CreateReader());
        Assert.False(read.IsCompleted);

        _time.Advance(HidProtocolReader.DefaultReplyTimeout);
        Assert.Empty(await read.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_silent_station_does_not_hold_back_the_others()
    {
        _transport.Add(Base1, UsagePage, Usage); // never answers
        Station(Base2, Status(level: 8));
        var found = new System.Collections.Concurrent.ConcurrentQueue<WirelessDevice>();
        var read = CreateReader().ReadAllAsync(found.Enqueue, TestContext.Current.CancellationToken);

        for (int i = 0; i < 500 && found.IsEmpty; i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal(Base2, Assert.Single(found).Id); // reported while Base1 is still waiting for its reply
        Assert.False(read.IsCompleted);

        _time.Advance(HidProtocolReader.DefaultReplyTimeout);
        Assert.Equal(Base2, Assert.Single(await read.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Id);
    }

    [Fact]
    public async Task Silent_stations_wait_for_one_reply_timeout_together_not_one_each()
    {
        var first = _transport.Add(Base1, UsagePage, Usage);
        var second = _transport.Add(Base2, UsagePage, Usage);
        var read = Read(CreateReader());
        for (int i = 0; i < 500 && (first.Requests.Count == 0 || second.Requests.Count == 0); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken); // both requests are out

        _time.Advance(HidProtocolReader.DefaultReplyTimeout);
        Assert.Empty(await read.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_failing_station_does_not_stop_the_others()
    {
        Station(Base1, Status()).WriteFailure = new IOException("gone");
        Station(Base2, Status(level: 2));

        Assert.Equal(Base2, Assert.Single(await Read(CreateReader())).Id);
    }

    [Fact]
    public async Task A_station_that_cannot_be_opened_is_skipped()
    {
        Station(Base1, Status()).CanOpen = false;
        Assert.Empty(await Read(CreateReader()));
    }

    [Fact]
    public async Task Cancelling_the_read_cancels_instead_of_timing_out()
    {
        _transport.Add(Base1, UsagePage, Usage);
        using var cts = new CancellationTokenSource();
        var read = CreateReader().ReadAllAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_table_entry_without_its_protocol_is_rejected()
    {
        DeviceDescriptor[] table = [SteelSeriesDevices.Table[0] with { Protocol = "missing" }];
        Assert.Throws<ArgumentException>(() => new HidProtocolReader(new ProviderInfo("t", "T", ProviderCapabilities.None),
            table, SteelSeriesDevices.Protocols, _transport, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void One_filter_per_collection_with_the_tables_product_ids()
    {
        DeviceDescriptor[] table =
        [
            new(0x1038, 0x1111, "A", DeviceKind.Headphones, SteelSeriesNovaProProtocol.ProtocolId, 0xFFC0, 1),
            new(0x1038, 0x2222, "B", DeviceKind.Headphones, SteelSeriesNovaProProtocol.ProtocolId, 0xFFC0, 1),
            new(0x1038, 0x3333, "C", DeviceKind.Mouse, SteelSeriesNovaProProtocol.ProtocolId, 0xFFC0, 2),
        ];
        var reader = new HidProtocolReader(new ProviderInfo("t", "T", ProviderCapabilities.None),
            table, SteelSeriesDevices.Protocols, _transport, TimeSpan.FromSeconds(30));

        Assert.Equal(2, reader.Filters.Count);
        Assert.Equal(new ushort[] { 0x1111, 0x2222 }, reader.Filters.Single(f => f.Usage == 1).ProductIds);
        Assert.Equal(new ushort[] { 0x3333 }, reader.Filters.Single(f => f.Usage == 2).ProductIds);
    }

    // ---- events ----

    [Fact]
    public void Arrival_and_removal_request_a_debounced_read()
    {
        var reader = CreateReader();
        reader.StartWatching();
        _transport.Arrive(Base1, UsagePage, Usage);
        _transport.Remove(Base1);

        Assert.Equal(2, _events.Count);
        Assert.All(_events, e => Assert.Equal(HidProtocolReader.HidChangeDelay, Assert.IsType<ReaderEvent.RefreshRequested>(e).Delay));
    }

    [Fact]
    public void Arrival_of_another_product_is_ignored()
    {
        var reader = CreateReader();
        reader.StartWatching();
        _transport.Arrive(@"\\?\HID#VID_1038&PID_FFFF#x", UsagePage, Usage);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Without_watching_no_listeners_are_opened()
    {
        Station(Base1, Status());
        await Read(CreateReader());
        Assert.Empty(_transport.Listeners);
    }

    [Fact]
    public async Task While_watching_every_present_station_gets_one_listener_also_when_offline()
    {
        Station(Base1, Status());
        Station(Base2, Status(state: 0x01));
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);
        await Read(reader);

        Assert.Equal([Base1, Base2], _transport.Listeners.Select(l => l.Path).Order());
    }

    [Fact]
    public async Task Listener_of_a_removed_station_is_closed_on_the_next_read()
    {
        Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);
        _transport.Remove(Base1);
        await Read(reader);

        Assert.True(Assert.Single(_transport.Listeners).Disposed);
    }

    [Fact]
    public async Task Status_reply_with_the_known_values_is_no_news()
    {
        Station(Base1, Status(level: 6));
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(Base1, Status(level: 6));
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Status_reply_with_new_values_requests_a_read()
    {
        Station(Base1, Status(level: 6));
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(Base1, Status(level: 5));
        Assert.Equal(HidProtocolReader.ReportDelay, Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events)).Delay);
    }

    [Fact]
    public async Task Answers_to_other_queries_are_ignored_unsolicited_reports_request_a_read()
    {
        Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(Base1, [0x06, 0xB7, 0x04]);
        Assert.Empty(_events);
        _transport.Push(Base1, [0x07, 0x25, 0x01]);
        Assert.Contains("unsolicited", Assert.Single(_events).Reason);
    }

    [Fact]
    public async Task Ended_listener_requests_a_read_and_is_reopened_by_it()
    {
        Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Listeners[0].End();
        Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events));
        await Read(reader);
        Assert.Equal(2, _transport.Listeners.Count);
        Assert.False(_transport.Listeners[1].Disposed);
    }

    [Fact]
    public async Task Stop_watching_closes_listeners_and_the_watcher()
    {
        Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        reader.StartWatching(); // twice is once
        await Read(reader);
        Assert.Equal(1, _transport.WatchCount);

        reader.StopWatching();
        reader.StopWatching();
        Assert.Equal(0, _transport.WatchCount);
        Assert.True(Assert.Single(_transport.Listeners).Disposed);
    }

    // ---- several queries, Windows report ids ----

    private const string Nova7 = @"\\?\HID#VID_1038&PID_22A1&MI_03#7&fff&0&0000#{x}";
    private const string Alpha2 = @"\\?\HID#VID_03F0&PID_08BE&MI_02#7&ggg&0&0000#{x}";

    [Fact]
    public async Task Leading_zero_report_id_from_windows_is_dropped_before_decoding()
    {
        var headset = _transport.Add(Nova7, UsagePage, Usage);
        headset.Answer = request => request is [0x00, 0xB0] ? [[0x00, 0xB0, 0x00, 0x3F, 0x03]] : [];
        var device = Assert.Single(await Read(CreateReader()));
        Assert.Equal(new BatteryState(63, false), device.Battery);
    }

    private HidProtocolReader HyperXReader()
    {
        var reader = new HidProtocolReader(new ProviderInfo("hyperx", "HyperX", ProviderCapabilities.None),
            HyperXDevices.Table, HyperXDevices.Protocols, _transport, TimeSpan.FromSeconds(60), time: _time);
        reader.Changed += (_, e) => _events.Add(e);
        return reader;
    }

    [Fact]
    public async Task Queries_are_sent_in_order_and_all_replies_decoded()
    {
        var station = _transport.Add(Alpha2, 0xFF13, 0xFF00);
        station.Answer = request => request switch
        {
            [0x52, 0x01, ..] => [[0xFF, 0x00], [0x53, 0x01, 0x01]], // an acknowledgement first
            [0x50, 0x02, ..] => [[0x51, 0x02, 0x5B, 0x01]],
            _ => [],
        };
        var device = Assert.Single(await Read(HyperXReader()));

        Assert.Equal(new BatteryState(91, true), device.Battery);
        Assert.Equal([[0x52, 0x01], [0x50, 0x02]], station.Requests);
    }

    [Fact]
    public async Task A_stopping_reply_skips_the_remaining_queries()
    {
        var station = _transport.Add(Alpha2, 0xFF13, 0xFF00);
        station.Answer = request => request is [0x52, 0x01, ..] ? [[0x53, 0x01, 0x00]] : [];
        Assert.Empty(await Read(HyperXReader()));
        Assert.Single(station.Requests);
    }

    [Fact]
    public async Task Listener_compares_each_reply_with_the_one_to_the_same_query()
    {
        var station = _transport.Add(Alpha2, 0xFF13, 0xFF00);
        station.Answer = request => request switch
        {
            [0x52, 0x01, ..] => [[0x53, 0x01, 0x01]],
            [0x50, 0x02, ..] => [[0x51, 0x02, 0x40, 0x00]],
            _ => [],
        };
        var reader = HyperXReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(Alpha2, [0x53, 0x01, 0x01]);
        _transport.Push(Alpha2, [0x51, 0x02, 0x40, 0x00]);
        _transport.Push(Alpha2, [0xFF, 0x01]); // acknowledgement: no news
        Assert.Empty(_events);
        _transport.Push(Alpha2, [0x51, 0x02, 0x3F, 0x00]);
        Assert.Single(_events);
    }

    // ---- presence cache: no enumeration while nothing changes ----

    /// <summary>A station plugged in and reported to the watchers.</summary>
    private void Arrive(string path, byte[] status) =>
        _transport.Arrive(path, UsagePage, Usage).Answer = request => request is [0x06, 0xB0, ..] ? [status] : [];

    private int Scans(HidProtocolReader reader) => _transport.FindCount / reader.Filters.Count;

    [Fact]
    public async Task Without_watching_every_read_enumerates()
    {
        var reader = CreateReader();
        await Read(reader);
        await Read(reader);
        Assert.Equal(2, Scans(reader));
    }

    [Fact]
    public async Task While_watching_with_nothing_present_polls_do_no_enumeration()
    {
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader); // the first read always scans
        for (int i = 0; i < 10; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(5));
            Assert.Empty(await Read(reader));
        }
        Assert.Equal(1, Scans(reader));
    }

    [Fact]
    public async Task Arrival_brings_back_the_enumeration_and_finds_the_device()
    {
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        Station(Base1, Status(level: 6));
        Assert.Empty(await Read(reader)); // plugged in, but not reported yet: still cached
        Arrive(Base1, Status(level: 6));
        Assert.Single(await Read(reader));
        Assert.Equal(2, Scans(reader));

        // Right after a change scans are not trusted (a collection may enumerate late) …
        _time.Advance(TimeSpan.FromSeconds(5));
        await Read(reader);
        Assert.Equal(3, Scans(reader));
        // … after the settle time the found path is kept, and polls only read the device.
        _time.Advance(HidProtocolReader.PresenceSettleTime);
        await Read(reader);
        Assert.Single(await Read(reader));
        Assert.Equal(4, Scans(reader));
    }

    [Fact]
    public async Task Known_paths_are_read_without_enumeration_until_a_removal()
    {
        var station = Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);
        Assert.Single(await Read(reader));
        Assert.Equal(1, Scans(reader));
        Assert.Equal(2, station.Requests.Count);

        _transport.Remove(Base1);
        Assert.Empty(await Read(reader));
        Assert.Equal(2, Scans(reader));
    }

    [Fact]
    public async Task Ended_listener_and_unopenable_collection_drop_the_cache()
    {
        var station = Station(Base1, Status());
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Listeners[0].End();
        await Read(reader);
        Assert.Equal(2, Scans(reader));

        _time.Advance(HidProtocolReader.PresenceSettleTime);
        await Read(reader); // scans and caches again
        station.CanOpen = false;
        await Read(reader); // cached path can't be opened …
        await Read(reader); // … so this one looks again
        Assert.Equal(4, Scans(reader));
    }

    [Fact]
    public async Task Rescan_request_and_the_full_scan_interval_enumerate_again()
    {
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        reader.RescanOnNextRead();
        await Read(reader);
        Assert.Equal(2, Scans(reader));

        _time.Advance(HidProtocolReader.FullScanInterval);
        await Read(reader);
        await Read(reader);
        Assert.Equal(3, Scans(reader));
    }

    [Fact]
    public async Task Provider_polls_cost_nothing_without_a_device_but_manual_refresh_and_arrival_scan()
    {
        var reader = new HidProtocolReader(new ProviderInfo("test", "Test", ProviderCapabilities.None),
            SteelSeriesDevices.Table, SteelSeriesDevices.Protocols, _transport, TimeSpan.FromSeconds(5), time: _time);
        using var provider = new ReaderBatteryProvider(reader, time: _time);
        provider.Start(); // first read at once
        for (int i = 0; i < 12; i++) _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, Scans(reader));

        await provider.RefreshNowAsync(); // tray "refresh", resume from sleep
        Assert.Equal(2, Scans(reader));

        Arrive(Base1, Status());
        _time.Advance(HidProtocolReader.HidChangeDelay);
        Assert.Equal(3, Scans(reader));
        Assert.Single(provider.Devices);
    }

    [Fact]
    public async Task The_devices_own_reply_to_our_query_does_not_trigger_another_read()
    {
        var station = Station(Base1, Status(level: 6));
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader); // opens the listener

        // Windows hands the reply to every open handle: the listener sees it too, while our read is under way.
        var changed = Status(level: 5);
        station.Answer = request =>
        {
            if (request is not [0x06, 0xB0, ..]) return [];
            _transport.Push(Base1, changed);
            return [changed];
        };
        Assert.Equal(new BatteryState(62, false), Assert.Single(await Read(reader)).Battery);
        Assert.Empty(_events);

        // Afterwards the same values are known; new ones (another program's query) still are news.
        _transport.Push(Base1, changed);
        Assert.Empty(_events);
        _transport.Push(Base1, Status(level: 4));
        Assert.Single(_events);
    }
}

/// <summary>Corsair Bragi through the shared reader: the receiver names the device behind it.</summary>
public class CorsairBragiReaderTests
{
    /// <summary>An input report as Windows reads it: report id 0, then 64 bytes.</summary>
    private static byte[] Report(params byte[] start)
    {
        var report = new byte[65];
        start.CopyTo(report, 0);
        return report;
    }

    private const string Receiver = @"\\?\HID#VID_1B1C&PID_1BA6&MI_01&Col02#8&aaa&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    [Fact]
    public async Task Names_the_device_behind_a_generic_receiver_and_ignores_its_own_replies()
    {
        var transport = new FakeHidTransport();
        var receiver = transport.Add(Receiver, 0xFF42, 0x0001);
        receiver.Answer = request => request switch
        {
            [0x00, 0x09, 0x02, 0x12] => [Report(0x00, 0x09, 0x02, 0x00, 0xB6, 0x1B)],
            [0x00, 0x09, 0x02, 0x0F] => [Report(0x00, 0x09, 0x02, 0x00, 0x84, 0x03)], // 900
            [0x00, 0x09, 0x02, 0x10] => [Report(0x00, 0x09, 0x02, 0x00, 0x02, 0x00)],
            _ => [],
        };
        var reader = new HidProtocolReader(new ProviderInfo("corsair", "Corsair", ProviderCapabilities.ChargingState),
            Wireless_Battery_Monitor_Widget.Providers.Corsair.CorsairDevices.Table,
            Wireless_Battery_Monitor_Widget.Providers.Corsair.CorsairDevices.Protocols, transport, TimeSpan.FromSeconds(60));
        var events = new List<ReaderEvent>();
        reader.Changed += (_, e) => events.Add(e);
        reader.StartWatching();

        var device = Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Corsair K70 PRO MINI Wireless", device.Name);
        Assert.Equal(DeviceKind.Keyboard, device.Kind);
        Assert.Equal(new BatteryState(90, false), device.Battery);

        // The listener sees the same replies (another program's queries): no read storm.
        transport.Push(Receiver, Report(0x00, 0x09, 0x02, 0x00, 0x84, 0x03));
        transport.Push(Receiver, Report(0x00, 0x09, 0x01, 0x36, 0x02)); // a notification
        Assert.Empty(events);
    }
}

public class SonyInzoneProtocolTests
{
    private static readonly DeviceDescriptor H5 = Wireless_Battery_Monitor_Widget.Providers.Sony.SonyDevices.Table[0];
    private static readonly Wireless_Battery_Monitor_Widget.Providers.Sony.SonyInzoneProtocol Protocol = new();

    /// <summary>A vendor event to the PC with a correct checksum, padded to the 64-byte report.</summary>
    private static byte[] Event(byte eventId, byte type, ushort transaction, params byte[] payload)
    {
        int length = 12 + payload.Length;
        var report = new byte[64];
        byte[] head = [0x02, (byte)length, 0x04, 0xFF, (byte)(8 + payload.Length), 0x00, 0x96, 0xC3, 0x14, eventId, type, (byte)transaction, (byte)(transaction >> 8)];
        head.CopyTo(report, 0);
        payload.CopyTo(report, 13);
        int sum = 0;
        for (int i = 5; i <= length; i++) sum += report[i];
        report[length + 1] = (byte)sum;
        return report;
    }

    [Fact]
    public void A_push_from_the_dongle_is_not_the_reply_but_a_battery_push_is_news()
    {
        var query = Protocol.Queries(H5)[0];
        var push = Event(0x04, 0xA0, 1, 0, 60);
        Assert.False(query.IsReply(push));
        Assert.False(Protocol.IsOtherReply(H5, push));
        Assert.True(Protocol.IsOtherReply(H5, Event(0x22, 0xA0, 1, 30))); // chat mix
    }

    [Fact]
    public void A_bad_checksum_is_no_reply()
    {
        var reply = Event(0x04, 0x10, 2, 0, 60);
        reply[15] ^= 0xFF;
        Assert.False(Protocol.Queries(H5)[0].IsReply(reply));
    }
}

/// <summary>Polled input reports through the shared reader (Audeze Maxwell).</summary>
public class PolledInputReaderTests
{
    private const string Dongle = @"\\?\HID#VID_3329&PID_4B19&MI_03#8&aaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private static byte[] Report(params byte[] message)
    {
        var r = new byte[63];
        r[0] = 0x07; r[1] = (byte)message.Length; r[2] = 0x80;
        message.CopyTo(r, 3);
        return r;
    }

    private static HidProtocolReader Reader(FakeHidTransport transport) =>
        new(new ProviderInfo("audeze", "Audeze", ProviderCapabilities.None),
            Wireless_Battery_Monitor_Widget.Providers.Audeze.AudezeDevices.Table,
            Wireless_Battery_Monitor_Widget.Providers.Audeze.AudezeDevices.Protocols, transport, TimeSpan.FromMinutes(1));

    [Fact]
    public async Task Skips_the_acknowledgement_and_reads_the_result()
    {
        var transport = new FakeHidTransport();
        var dongle = transport.Add(Dongle, 0xFF13, 0x0001);
        dongle.Answer = _ => [Report(0x05, 0x5B, 0x03, 0x00, 0xD6, 0x0C, 0x00), Report(0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x00, 0x42)];

        var device = Assert.Single(await Reader(transport).ReadAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new BatteryState(66, null), device.Battery);
        Assert.Single(dongle.Requests);
    }

    [Fact]
    public async Task A_switched_off_headset_gives_no_reading()
    {
        var transport = new FakeHidTransport();
        transport.Add(Dongle, 0xFF13, 0x0001);
        Assert.Empty(await Reader(transport).ReadAllAsync(TestContext.Current.CancellationToken));
    }
}
