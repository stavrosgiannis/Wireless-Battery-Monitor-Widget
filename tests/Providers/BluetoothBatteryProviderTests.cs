using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class BluetoothBatteryProviderTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Poll = TimeSpan.FromMinutes(5);
    private static readonly Guid Headset = Guid.Parse("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Mouse = Guid.Parse("22222222-0000-0000-0000-000000000002");

    private readonly FakeTimeProvider _time = new();
    private readonly FakeBluetoothSource _source = new();

    private BluetoothBatteryProvider Create() =>
        new(_source, _time) { DisposeWait = TimeSpan.FromMilliseconds(50) };

    /// <summary>Started, with the headset connected and the initial enumeration completed and read.</summary>
    private BluetoothBatteryProvider StartWithHeadset()
    {
        _source.PnpLevels[Headset] = 70;
        var provider = Create();
        provider.Start();
        _source.Watcher.Add("headset", "Headset", container: Headset);
        _source.Watcher.Complete();
        _time.Advance(Debounce);
        return provider;
    }

    [Fact]
    public void Enumeration_is_read_once_300_ms_after_it_completes()
    {
        _source.PnpLevels[Headset] = 70;
        using var provider = Create();
        int events = 0;
        provider.DevicesChanged += (_, _) => events++;
        provider.Start();
        Assert.Equal(1, _source.Watcher.StartCount);

        _source.Watcher.Add("headset", "Headset", container: Headset);
        _source.Watcher.Add("mouse", "Mouse", container: Mouse);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0, _source.PnpReads); // no read per endpoint during the enumeration

        _source.Watcher.Complete();
        _time.Advance(Debounce - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _source.PnpReads);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(["Headset", "Mouse"], provider.Devices.Select(d => d.Name));
        Assert.Equal(70, provider.Devices[0].Battery?.Percent);
        Assert.Null(provider.Devices[1].Battery);
        Assert.Equal(1, events);
    }

    [Fact]
    public void A_burst_of_events_becomes_one_read_300_ms_after_the_last()
    {
        using var provider = StartWithHeadset();
        int reads = _source.PnpReads;

        _source.Watcher.Update("headset", new() { [BluetoothEndpoint.NameKey] = "Headset Pro" });
        _time.Advance(TimeSpan.FromMilliseconds(200));
        _source.PnpWatches.Single().Raise(); // the PnP battery property changed
        _time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(reads, _source.PnpReads); // re-armed, not yet due
        _time.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal(reads + 1, _source.PnpReads);
        Assert.Equal("Headset Pro", Assert.Single(provider.Devices).Name);
    }

    [Fact]
    public void Updated_for_an_unknown_endpoint_is_ignored()
    {
        using var provider = StartWithHeadset();
        int reads = _source.PnpReads;
        _source.Watcher.Update("nobody", new() { [BluetoothEndpoint.IsConnectedKey] = true });
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(reads, _source.PnpReads);
    }

    [Fact]
    public void Poll_reads_only_after_the_enumeration_completed()
    {
        using var provider = Create();
        provider.Start();
        _time.Advance(Poll);
        Assert.Equal(0, _source.PnpReads + _source.ClassifyCalls);

        _source.Watcher.Add("headset", "Headset", container: Headset);
        _source.Watcher.Complete();
        _time.Advance(Debounce);
        Assert.Equal(1, _source.PnpReads);
        _time.Advance(Poll - Debounce); // the second poll tick
        Assert.Equal(2, _source.PnpReads);
    }

    [Fact]
    public void Disconnect_drops_the_device_and_releases_its_watch()
    {
        using var provider = StartWithHeadset();
        var watch = Assert.Single(_source.PnpWatches);
        Assert.Equal(Headset.ToString(), watch.Target);

        _source.Watcher.Update("headset", new() { [BluetoothEndpoint.IsConnectedKey] = false });
        _time.Advance(Debounce);

        Assert.Empty(provider.Devices);
        Assert.True(watch.Disposed);
    }

    [Fact]
    public void Removed_endpoint_releases_its_GATT_subscription()
    {
        _source.GattLevels["le"] = 30;
        _source.GattNotifies.Add("le");
        using var provider = StartWithHeadset();
        _source.Watcher.Add("le", "Mouse", container: Mouse, lowEnergy: true);
        _time.Advance(Debounce);
        var subscription = Assert.Single(_source.Subscriptions);
        Assert.Equal(30, provider.Devices.Single(d => d.Id == "le").Battery?.Percent);

        _source.Watcher.Remove("le");
        _time.Advance(Debounce);

        Assert.True(subscription.Disposed);
        Assert.Equal("headset", Assert.Single(provider.Devices).Id);
        Assert.False(Assert.Single(_source.PnpWatches, w => w.Target == Headset.ToString()).Disposed);
    }

    [Fact]
    public void GATT_notification_is_read_from_the_subscription_without_a_new_GATT_read()
    {
        _source.GattLevels["le"] = 30;
        _source.GattNotifies.Add("le");
        using var provider = Create();
        provider.Start();
        _source.Watcher.Add("le", "Mouse", container: Mouse, lowEnergy: true);
        _source.Watcher.Complete();
        _time.Advance(Debounce);

        _source.Subscriptions.Single().Notify(120); // a device that reports nonsense is clamped too
        _time.Advance(Debounce);

        Assert.Equal(100, Assert.Single(provider.Devices).Battery?.Percent);
        Assert.Equal(1, _source.Calls.Count(c => c == "subscribe:le"));
        Assert.DoesNotContain("gatt:le", _source.Calls);
    }

    [Fact]
    public async Task Device_without_GATT_notifications_is_read_on_every_refresh()
    {
        _source.GattLevels["le"] = 30;
        using var provider = Create();
        provider.Start();
        _source.Watcher.Add("le", "Mouse", container: Mouse, lowEnergy: true);
        _source.Watcher.Complete();
        _time.Advance(Debounce); // first read: the subscription attempt reads once
        Assert.Equal(30, Assert.Single(provider.Devices).Battery?.Percent);

        _source.GattLevels["le"] = 25;
        await provider.RefreshNowAsync();

        Assert.Equal(25, Assert.Single(provider.Devices).Battery?.Percent);
        Assert.Equal(["subscribe:le", "gatt:le"], _source.Calls.Where(c => !c.StartsWith("pnp:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Kind_is_cached_but_a_failed_classification_is_retried()
    {
        _source.FailClassify = true;
        using var provider = Create();
        provider.Start();
        _source.Watcher.Add("buds", "Galaxy Buds", container: Headset);
        _source.Watcher.Complete();
        _time.Advance(Debounce);
        Assert.Equal(BluetoothKindClassifier.FromName("Galaxy Buds"), Assert.Single(provider.Devices).Kind);

        _source.FailClassify = false;
        _source.Kinds["buds"] = DeviceKind.Mouse;
        await provider.RefreshNowAsync();
        Assert.Equal(DeviceKind.Mouse, Assert.Single(provider.Devices).Kind);
        int calls = _source.ClassifyCalls;

        await provider.RefreshNowAsync();
        Assert.Equal(calls, _source.ClassifyCalls);
    }

    [Fact]
    public async Task Poll_and_events_during_a_slow_read_become_one_follow_up_read()
    {
        using var provider = StartWithHeadset();
        var gate = new SemaphoreSlim(0);
        _source.PnpGate = gate;
        _time.Advance(Poll - Debounce); // a poll; its read hangs on the gate
        Assert.Equal(2, _source.PnpReads);

        for (int i = 0; i < 3; i++) _time.Advance(Poll);
        _source.PnpWatches.Single().Raise();
        _time.Advance(Debounce);
        Assert.Equal(2, _source.PnpReads); // nothing queued up behind the running read

        gate.Release();
        await WaitUntilAsync(() => _source.PnpReads == 3); // exactly one follow-up for all of them
        gate.Release();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(3, _source.PnpReads);
        Assert.Equal(1, _source.MaxConcurrentReads);
    }

    [Fact]
    public async Task Manual_refresh_waits_for_a_running_read()
    {
        using var provider = StartWithHeadset();
        var gate = new SemaphoreSlim(0);
        _source.PnpGate = gate;
        var first = provider.RefreshNowAsync();
        var second = provider.RefreshNowAsync();
        Assert.False(second.IsCompleted);

        gate.Release(2);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(3, _source.PnpReads);
        Assert.Equal(1, _source.MaxConcurrentReads);
    }

    [Fact]
    public void Aborted_watcher_is_restarted_after_5_s_doubling_while_it_keeps_failing()
    {
        using var provider = StartWithHeadset();

        _source.Watcher.Abort();
        _time.Advance(TimeSpan.FromSeconds(5) - TimeSpan.FromMilliseconds(1));
        Assert.Single(_source.Watchers);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, _source.Watchers.Count);
        Assert.Equal(1, _source.Watcher.StartCount);

        _source.Watcher.Abort(); // again, before its enumeration completed
        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(2, _source.Watchers.Count);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(3, _source.Watchers.Count);

        _source.Watcher.Complete(); // a completed enumeration resets the backoff
        _source.Watcher.Abort();
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(4, _source.Watchers.Count);
    }

    [Fact]
    public void Restart_backoff_is_capped_at_5_min()
    {
        _source.FailWatcherStart = true; // every watcher fails to start
        using var provider = Create();
        provider.Start();
        int[] seconds = [5, 10, 20, 40, 80, 160, 300, 300];
        TimeSpan[] delays = seconds.Select(s => TimeSpan.FromSeconds(s)).ToArray();
        for (int i = 0; i < delays.Length; i++)
        {
            _time.Advance(delays[i] - TimeSpan.FromMilliseconds(1));
            Assert.Equal(i + 1, _source.Watchers.Count);
            _time.Advance(TimeSpan.FromMilliseconds(1));
            Assert.Equal(i + 2, _source.Watchers.Count);
        }
    }

    [Fact]
    public void Restarted_watcher_drops_endpoints_it_does_not_report_again()
    {
        using var provider = StartWithHeadset();
        _source.Watcher.Add("mouse", "Mouse", container: Mouse);
        _time.Advance(Debounce);
        Assert.Equal(2, provider.Devices.Count);
        var old = _source.Watcher;

        old.Abort();
        _time.Advance(TimeSpan.FromSeconds(5));
        _source.Watcher.Add("headset", "Headset", container: Headset);
        _time.Advance(Debounce);
        Assert.Equal(2, provider.Devices.Count); // the known endpoints are kept until the enumeration is done

        old.Add("ghost", "Ghost", container: Guid.NewGuid()); // a replaced watcher is not listened to
        _source.Watcher.Complete();
        _time.Advance(Debounce);

        Assert.Equal("headset", Assert.Single(provider.Devices).Id);
        Assert.True(_source.PnpWatches.Single(w => w.Target == Mouse.ToString()).Disposed);
    }

    [Fact]
    public void Abort_of_a_replaced_watcher_does_not_restart_again()
    {
        using var provider = StartWithHeadset();
        var old = _source.Watcher;
        old.Abort();
        _time.Advance(TimeSpan.FromSeconds(5));
        old.Abort();
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(2, _source.Watchers.Count);
    }

    [Fact]
    public void Dispose_stops_the_watcher_timers_and_watches_once()
    {
        var provider = StartWithHeadset();
        int reads = _source.PnpReads;
        provider.Dispose();
        provider.Dispose();

        Assert.Equal(1, _source.Watcher.StopCount);
        Assert.True(_source.PnpWatches.Single().Disposed);
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(reads, _source.PnpReads);
    }

    [Fact]
    public void Dispose_cancels_a_pending_watcher_restart()
    {
        var provider = StartWithHeadset();
        _source.Watcher.Abort();
        provider.Dispose();
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Single(_source.Watchers);
    }

    [Fact]
    public async Task Dispose_during_a_running_read_leaves_the_cleanup_to_that_read()
    {
        var provider = StartWithHeadset();
        var gate = new SemaphoreSlim(0);
        _source.PnpGate = gate;
        var refresh = provider.RefreshNowAsync();

        provider.Dispose(); // gives up waiting for the read after DisposeWait
        Assert.False(refresh.IsCompleted);
        Assert.False(_source.PnpWatches.Single().Disposed);

        gate.Release();
        await refresh.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(_source.PnpWatches.Single().Disposed);

        await provider.RefreshNowAsync(); // after dispose: nothing happens
        Assert.Equal(2, _source.PnpReads);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
}
