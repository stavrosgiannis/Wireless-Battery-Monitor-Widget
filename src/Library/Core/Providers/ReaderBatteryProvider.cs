using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Core.Providers;

/// <summary>
/// Turns an <see cref="IBatteryReader"/> into a provider. Reads right after start; after that a plain reader
/// is polled every <see cref="DefaultInterval"/>, while an <see cref="IWatchingBatteryReader"/> is re-read
/// (debounced) when it reports a change and only polled at its safety interval. One read or update runs
/// at a time; a poll or event read that comes while another read runs does not queue up behind it but is
/// merged into one follow-up read when the running one is done (see <see cref="RefreshCoalescedAsync"/>);
/// a failing reader yields an unchanged device list instead of an exception. A device the reader
/// finds that is not shown yet is shown at once, before the rest of the read is done (devices already shown
/// are updated, and devices gone are removed, when the read is complete).
/// </summary>
public sealed class ReaderBatteryProvider : IBatteryProvider
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(60);

    private readonly IBatteryReader _reader;
    private readonly IWatchingBatteryReader? _watching;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _debounceGate = new();
    private readonly Lock _publishGate = new();
    private ITimer? _pollTimer;
    private ITimer? _debounceTimer;
    private IReadOnlyList<WirelessDevice> _devices = [];

    /// <summary>
    /// 1 when a poll or event read was asked for while the refresh lock was busy; the next one to release the
    /// lock runs it. Interlocked, because timer callbacks and lock holders race on it.
    /// </summary>
    private int _pending;

    /// <param name="time">Clock for the poll and debounce timers; the system clock by default (tests pass a fake).</param>
    public ReaderBatteryProvider(IBatteryReader reader, TimeSpan? interval = null, TimeProvider? time = null)
    {
        _reader = reader;
        _time = time ?? TimeProvider.System;
        _watching = reader as IWatchingBatteryReader;
        _interval = interval ?? _watching?.SafetyPollInterval ?? DefaultInterval;
    }

    public ProviderInfo Info => _reader.Info;

    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    public IReadOnlyList<WirelessDevice> Devices => _devices;

    public void Start()
    {
        if (_pollTimer is not null) return;
        _debounceTimer = _time.CreateTimer(_ => _ = RefreshCoalescedAsync("event"), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (_watching is not null)
        {
            _watching.Changed += OnReaderEvent;
            try
            {
                _watching.StartWatching();
            }
            catch (Exception ex)
            {
                // Without its watchers the reader still works through the safety poll.
                AppLog.Error(Info.Id, $"Could not start watching: {ex}");
            }
        }
        _pollTimer = _time.CreateTimer(_ => _ = RefreshCoalescedAsync("poll"), null, TimeSpan.Zero, _interval);
    }

    /// <summary>A manual refresh waits for a running read and then reads again itself.</summary>
    public async Task RefreshNowAsync()
    {
        if (_shutdown.IsCancellationRequested) return;
        _watching?.RescanOnNextRead(); // manual or after resume: don't trust what the watchers reported
        await _refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await ReadLockedAsync("manual").ConfigureAwait(false);
        }
        finally
        {
            ReleaseLock();
        }
    }

    /// <summary>
    /// A read for a timer (poll or debounced event). These must not wait for the lock: when a read is slower
    /// than the interval (a hanging device, a slow Bluetooth stack) every tick would add one more waiter, and
    /// they would all run back to back. Instead the request is marked pending, and whoever holds the lock
    /// runs exactly one follow-up read when it is done, however many requests came in meanwhile.
    /// </summary>
    private Task RefreshCoalescedAsync(string reason)
    {
        // Mark first, then try the lock: either we get it, or the holder sees the mark after its release.
        Interlocked.Exchange(ref _pending, 1);
        return RunPendingAsync(reason);
    }

    /// <summary>Runs pending reads while there are any and the lock is free; never waits for the lock.</summary>
    private async Task RunPendingAsync(string reason)
    {
        while (!_shutdown.IsCancellationRequested && Volatile.Read(ref _pending) == 1 && _refreshLock.Wait(0))
        {
            try
            {
                if (Interlocked.Exchange(ref _pending, 0) == 1)
                    await ReadLockedAsync(reason).ConfigureAwait(false);
            }
            finally
            {
                _refreshLock.Release();
            }
            reason = "pending";
        }
    }

    /// <summary>
    /// Releases the refresh lock after a manual read or a pushed update, then runs a read that was asked for
    /// meanwhile (the coalesced reads release the lock themselves and loop instead).
    /// </summary>
    private void ReleaseLock()
    {
        _refreshLock.Release();
        if (Volatile.Read(ref _pending) == 1 && !_shutdown.IsCancellationRequested)
            _ = RunPendingAsync("pending");
    }

    /// <summary>One read and publish. Call under the refresh lock.</summary>
    private async Task ReadLockedAsync(string reason)
    {
        try
        {
            var started = Stopwatch.GetTimestamp();
            var result = await _reader.ReadAllAsync(PublishFound, _shutdown.Token).ConfigureAwait(false);
            AppLog.Trace(Info.Id, $"read ({reason}): {result.Count} device(s) " +
                $"in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");
            Publish(result);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // shutting down
        }
        catch (Exception ex)
        {
            AppLog.Error(Info.Id, $"Refresh failed: {ex}");
        }
    }

    private void OnReaderEvent(object? sender, ReaderEvent e)
    {
        if (_shutdown.IsCancellationRequested) return;
        AppLog.Trace(Info.Id, $"event: {e.Reason}");
        switch (e)
        {
            case ReaderEvent.RefreshRequested request:
                ScheduleRefresh(request.Delay);
                break;
            case ReaderEvent.DeviceUpdated update:
                _ = ApplyUpdateAsync(update);
                break;
        }
    }

    /// <summary>Debounce: re-arming the one-shot timer merges requests; the read runs <paramref name="delay"/> after the latest.</summary>
    private void ScheduleRefresh(TimeSpan delay)
    {
        lock (_debounceGate) _debounceTimer?.Change(delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Applies a pushed value to the current snapshot; an unknown device needs a full read instead.</summary>
    private async Task ApplyUpdateAsync(ReaderEvent.DeviceUpdated update)
    {
        await _refreshLock.WaitAsync().ConfigureAwait(false);
        bool found = false;
        try
        {
            var devices = _devices.ToList();
            int index = devices.FindIndex(d => d.Id == update.DeviceId);
            if (index >= 0)
            {
                found = true;
                devices[index] = update.Update(devices[index]);
                Publish(devices);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error(Info.Id, $"Update failed: {ex}");
        }
        finally
        {
            ReleaseLock();
        }
        if (!found) ScheduleRefresh(TimeSpan.FromMilliseconds(300));
    }

    /// <summary>Raises <see cref="DevicesChanged"/> only when something actually changed. Call under the refresh lock.</summary>
    private void Publish(IReadOnlyList<WirelessDevice> devices)
    {
        lock (_publishGate)
        {
            if (devices.SequenceEqual(_devices)) return;
            _devices = devices;
            DevicesChanged?.Invoke(this, devices);
        }
    }

    /// <summary>
    /// A device found while a read is still running: shown at once if it is new. A device that is already
    /// shown waits for the complete result, and so does one with the name and kind of a shown device (most
    /// likely the same device seen twice, e.g. through its receiver and its cable, which the complete result
    /// sorts out). Called from the reader during a read, i.e. under the refresh lock, maybe from several threads.
    /// </summary>
    private void PublishFound(WirelessDevice device)
    {
        if (_shutdown.IsCancellationRequested) return;
        try
        {
            lock (_publishGate)
            {
                if (_devices.Any(d => string.Equals(d.Id, device.Id, StringComparison.OrdinalIgnoreCase)
                    || (d.Kind == device.Kind && string.Equals(d.Name, device.Name, StringComparison.OrdinalIgnoreCase))))
                    return;
                AppLog.Trace(Info.Id, $"found early: {device.Name}");
                _devices = [.. _devices, device];
                DevicesChanged?.Invoke(this, _devices);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error(Info.Id, $"Early publish failed: {ex}");
        }
    }

    public void Dispose()
    {
        if (_shutdown.IsCancellationRequested) return;
        _shutdown.Cancel();
        _pollTimer?.Dispose();
        _pollTimer = null;
        lock (_debounceGate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
        if (_watching is not null)
        {
            _watching.Changed -= OnReaderEvent;
            _watching.StopWatching();
        }
    }
}
