using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Core;

public class ReaderBatteryProviderTests
{
    private static readonly TimeSpan SafetyPoll = TimeSpan.FromMinutes(5);
    private readonly FakeTimeProvider _time = new();

    private ReaderBatteryProvider Start(IBatteryReader reader, TimeSpan? interval = null)
    {
        var provider = new ReaderBatteryProvider(reader, interval, _time);
        provider.Start();
        _time.Advance(TimeSpan.Zero);
        return provider;
    }

    private static Func<WirelessDevice, WirelessDevice> SetPercent(int percent) =>
        d => d with { Battery = new BatteryState(percent, false) };

    [Fact]
    public void Reads_at_start()
    {
        var reader = new FakeReader { Result = [Device("1")] };
        using var provider = Start(reader);
        Assert.Equal(1, reader.Reads);
        Assert.Equal("1", Assert.Single(provider.Devices).Id);
    }

    [Fact]
    public void Plain_reader_is_polled_every_60_seconds()
    {
        var reader = new FakeReader();
        using var provider = Start(reader);
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(1, reader.Reads);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, reader.Reads);
        _time.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(3, reader.Reads);
    }

    [Fact]
    public void Watching_reader_is_only_polled_at_its_safety_interval()
    {
        var reader = new FakeWatchingReader(SafetyPoll);
        using var provider = Start(reader);
        _time.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(1, reader.Reads);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Explicit_interval_wins()
    {
        var reader = new FakeWatchingReader(SafetyPoll);
        using var provider = Start(reader, TimeSpan.FromSeconds(10));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Raises_DevicesChanged_only_when_the_result_differs()
    {
        var reader = new FakeReader { Result = [Device("1", 50)] };
        var provider = new ReaderBatteryProvider(reader, null, _time);
        int events = 0;
        provider.DevicesChanged += (_, _) => events++;
        provider.Start();
        _time.Advance(TimeSpan.Zero);

        _time.Advance(TimeSpan.FromSeconds(60)); // same values, new list
        Assert.Equal(1, events);

        reader.Result = [Device("1", 40)];
        _time.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(2, events);
        provider.Dispose();
    }

    [Fact]
    public async Task Failing_read_keeps_the_last_list_and_does_not_throw()
    {
        var reader = new FakeReader { Result = [Device("1")] };
        using var provider = Start(reader);
        int events = 0;
        provider.DevicesChanged += (_, _) => events++;

        reader.Failure = new IOException("device gone");
        await provider.RefreshNowAsync();
        _time.Advance(TimeSpan.FromSeconds(60));

        Assert.Equal(3, reader.Reads);
        Assert.Single(provider.Devices);
        Assert.Equal(0, events);
    }

    [Fact]
    public void Reader_whose_watchers_fail_to_start_is_still_polled()
    {
        var reader = new FakeWatchingReader(SafetyPoll) { FailToStart = true };
        using var provider = Start(reader);
        _time.Advance(SafetyPoll);
        Assert.Equal(1, reader.StartCount);
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Refresh_requests_are_debounced_into_one_read_after_the_last()
    {
        var reader = new FakeWatchingReader(SafetyPoll);
        using var provider = Start(reader);
        var delay = TimeSpan.FromMilliseconds(500);

        reader.Raise(new ReaderEvent.RefreshRequested("a", delay));
        _time.Advance(TimeSpan.FromMilliseconds(200));
        reader.Raise(new ReaderEvent.RefreshRequested("b", delay));
        _time.Advance(TimeSpan.FromMilliseconds(200));
        reader.Raise(new ReaderEvent.RefreshRequested("c", delay));
        _time.Advance(TimeSpan.FromMilliseconds(499));
        Assert.Equal(1, reader.Reads);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, reader.Reads);

        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Pushed_update_for_a_known_device_needs_no_read()
    {
        var reader = new FakeWatchingReader(SafetyPoll) { Result = [Device("1", 50), Device("2", 80)] };
        using var provider = Start(reader);
        IReadOnlyList<WirelessDevice>? changed = null;
        provider.DevicesChanged += (_, devices) => changed = devices;

        reader.Raise(new ReaderEvent.DeviceUpdated("battery event", "1", SetPercent(45)));

        Assert.Equal(1, reader.Reads);
        Assert.NotNull(changed);
        Assert.Equal(45, provider.Devices[0].Battery!.Percent);
        Assert.Equal(80, provider.Devices[1].Battery!.Percent);
    }

    [Fact]
    public void Pushed_update_without_a_change_raises_nothing()
    {
        var reader = new FakeWatchingReader(SafetyPoll) { Result = [Device("1", 50)] };
        using var provider = Start(reader);
        int events = 0;
        provider.DevicesChanged += (_, _) => events++;

        reader.Raise(new ReaderEvent.DeviceUpdated("battery event", "1", SetPercent(50)));

        Assert.Equal(0, events);
    }

    [Fact]
    public void Pushed_update_for_an_unknown_device_schedules_a_read()
    {
        var reader = new FakeWatchingReader(SafetyPoll) { Result = [Device("1")] };
        using var provider = Start(reader);

        reader.Raise(new ReaderEvent.DeviceUpdated("battery event", "new", SetPercent(10)));
        _time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(1, reader.Reads);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public async Task Only_one_read_runs_at_a_time()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { Gate = gate };
        using var provider = new ReaderBatteryProvider(reader, null, _time);

        var first = provider.RefreshNowAsync();
        var second = provider.RefreshNowAsync();
        Assert.Equal(1, reader.Reads);

        gate.Release(2);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(2, reader.Reads);
        Assert.Equal(1, reader.MaxConcurrentReads);
    }

    [Fact]
    public async Task Poll_ticks_during_a_slow_read_become_one_follow_up_read()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { Gate = gate };
        using var provider = Start(reader); // the first read hangs on the gate

        for (int i = 0; i < 5; i++) _time.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(1, reader.Reads); // the ticks did not queue up behind the running read

        gate.Release();
        await WaitUntilAsync(() => reader.Reads == 2); // exactly one follow-up for all five ticks
        gate.Release();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(2, reader.Reads);
        Assert.Equal(1, reader.MaxConcurrentReads);

        _time.Advance(TimeSpan.FromSeconds(60)); // polling goes on as usual afterwards
        await WaitUntilAsync(() => reader.Reads == 3);
        gate.Release();
    }

    [Fact]
    public async Task Event_read_during_a_slow_read_runs_once_afterwards()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeWatchingReader(SafetyPoll) { Gate = gate };
        using var provider = Start(reader);

        reader.Raise(new ReaderEvent.RefreshRequested("a", TimeSpan.FromMilliseconds(100)));
        _time.Advance(TimeSpan.FromMilliseconds(100));
        _time.Advance(SafetyPoll); // and a poll tick on top
        Assert.Equal(1, reader.Reads);

        gate.Release();
        await WaitUntilAsync(() => reader.Reads == 2);
        gate.Release();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public async Task Poll_tick_during_a_manual_read_runs_once_afterwards()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { Gate = gate };
        using var provider = new ReaderBatteryProvider(reader, null, _time);
        var manual = provider.RefreshNowAsync();
        provider.Start();
        _time.Advance(TimeSpan.Zero); // the first poll finds the manual read running
        Assert.Equal(1, reader.Reads);

        gate.Release();
        await manual.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => reader.Reads == 2);
        gate.Release();
    }

    [Fact]
    public async Task Manual_refresh_still_waits_for_a_running_read()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { Gate = gate };
        using var provider = Start(reader);

        var manual = provider.RefreshNowAsync();
        Assert.False(manual.IsCompleted);
        gate.Release(2);
        await manual.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Start_twice_does_not_start_a_second_timer()
    {
        var reader = new FakeWatchingReader(SafetyPoll);
        using var provider = Start(reader);
        provider.Start();
        _time.Advance(TimeSpan.Zero);
        Assert.Equal(1, reader.Reads);
        Assert.Equal(1, reader.StartCount);
    }

    [Fact]
    public void Dispose_stops_timers_and_watchers_once()
    {
        var reader = new FakeWatchingReader(SafetyPoll);
        var provider = Start(reader);
        provider.Dispose();
        provider.Dispose();

        Assert.Equal(1, reader.StopCount);
        Assert.False(reader.HasSubscribers);
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, reader.Reads);
    }

    [Fact]
    public async Task Dispose_cancels_a_running_read_quietly()
    {
        var reader = new FakeReader { Gate = new SemaphoreSlim(0) };
        var provider = new ReaderBatteryProvider(reader, null, _time);
        var refresh = provider.RefreshNowAsync();

        provider.Dispose();

        await refresh.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(refresh.IsCompletedSuccessfully);
        await provider.RefreshNowAsync(); // after dispose: nothing happens
        Assert.Equal(1, reader.Reads);
    }

    [Fact]
    public async Task A_device_found_during_a_read_is_shown_before_the_read_is_done()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { FoundEarly = [Device("fast")], Result = [Device("fast"), Device("slow")], Gate = gate };
        var published = new List<IReadOnlyList<WirelessDevice>>();
        var provider = new ReaderBatteryProvider(reader, null, _time);
        provider.DevicesChanged += (_, devices) => published.Add(devices);
        provider.Start();
        _time.Advance(TimeSpan.Zero);

        Assert.Equal("fast", Assert.Single(provider.Devices).Id); // the slow one still reads
        gate.Release();
        await WaitUntilAsync(() => provider.Devices.Count == 2);
        Assert.Equal(["fast"], published[0].Select(d => d.Id));
        Assert.Equal(["fast", "slow"], published[^1].Select(d => d.Id));
        provider.Dispose();
    }

    [Fact]
    public async Task A_device_already_shown_is_only_updated_by_the_complete_read()
    {
        var gate = new SemaphoreSlim(0);
        var reader = new FakeReader { Result = [Device("1", 50)] };
        using var provider = Start(reader);
        reader.Gate = gate;
        reader.FoundEarly = [Device("1", 40), Device("2", 60, name: "1")]; // same id; same name and kind
        reader.Result = [Device("1", 40)];
        var refresh = provider.RefreshNowAsync();

        Assert.Equal(50, Assert.Single(provider.Devices).Battery?.Percent);
        gate.Release();
        await refresh.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(40, Assert.Single(provider.Devices).Battery?.Percent);
    }

    [Fact]
    public async Task A_device_gone_is_removed_when_the_read_is_complete()
    {
        var reader = new FakeReader { Result = [Device("1"), Device("2")] };
        using var provider = Start(reader);
        reader.FoundEarly = [Device("3")];
        reader.Result = [Device("3")];
        await provider.RefreshNowAsync();
        Assert.Equal("3", Assert.Single(provider.Devices).Id);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
}
