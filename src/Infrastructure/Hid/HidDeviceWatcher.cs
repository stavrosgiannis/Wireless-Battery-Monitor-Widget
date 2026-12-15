using Windows.Devices.Enumeration;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// Reports HID collections that match one of the given filters as they arrive or leave. Built on
/// <see cref="DeviceWatcher"/>: Windows pushes PnP interface notifications, so an idle watcher costs no CPU.
/// The initial enumeration is not reported; callers read the present devices themselves at start.
/// A watcher that Windows aborts (it happens, e.g. when the PnP service hiccups) is recreated after a short,
/// growing delay; once the new one has enumerated, the collections that came or went meanwhile are reported
/// as arrivals / removals, so callers re-read just as for a live change.
/// </summary>
internal sealed class HidDeviceWatcher : IDisposable
{
    private static readonly TimeSpan FirstRestartDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRestartDelay = TimeSpan.FromMinutes(5);

    private readonly HidDeviceFilter[] _filters;
    private readonly List<Slot> _slots = [];
    private readonly Lock _gate = new();
    private volatile bool _disposed;

    public HidDeviceWatcher(params HidDeviceFilter[] filters) => _filters = filters;

    /// <summary>Raised on a background thread.</summary>
    public event EventHandler<HidDeviceChange>? Changed;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _slots.Count > 0) return;
            // One watcher per usage page / usage; vendor and product ids are checked on the path.
            foreach (var filter in _filters.DistinctBy(f => (f.UsagePage, f.Usage)))
            {
                var slot = new Slot(filter);
                _slots.Add(slot);
                StartWatcher(slot);
            }
        }
    }

    /// <summary>Creates and starts the watcher of <paramref name="slot"/> (again, after an abort). Call under the gate.</summary>
    private void StartWatcher(Slot slot)
    {
        var filter = slot.Filter;
        string selector = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(filter.UsagePage, filter.Usage);
        var watcher = DeviceInformation.CreateWatcher(selector);
        // After an abort: what the old watcher knew, to report what changed while none was running.
        HashSet<string>? before = slot.Watcher is null ? null : slot.SnapshotPresent();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        slot.Present = present;
        // Written and read by WinRT callbacks on different thread-pool threads.
        int enumerated = 0;
        watcher.Added += (_, info) =>
        {
            lock (present) present.Add(info.Id);
            if (Volatile.Read(ref enumerated) == 1) Report(info.Id, arrived: true);
        };
        watcher.Removed += (_, update) =>
        {
            lock (present) present.Remove(update.Id);
            Report(update.Id, arrived: false);
        };
        watcher.Updated += (_, _) => { }; // required for Removed to be raised
        watcher.EnumerationCompleted += (_, _) =>
        {
            Interlocked.Exchange(ref enumerated, 1);
            lock (_gate) slot.Failures = 0;
            if (before is null) return;
            var now = slot.SnapshotPresent();
            AppLog.Info("HidWatcher", $"{filter.UsagePage:X4}/{filter.Usage:X4} restarted");
            foreach (var path in now.Except(before, StringComparer.OrdinalIgnoreCase)) Report(path, arrived: true);
            foreach (var path in before.Except(now, StringComparer.OrdinalIgnoreCase)) Report(path, arrived: false);
        };
        watcher.Stopped += (_, _) =>
        {
            AppLog.Info("HidWatcher", $"{filter.UsagePage:X4}/{filter.Usage:X4} stopped ({watcher.Status})");
            if (watcher.Status == DeviceWatcherStatus.Aborted) ScheduleRestart(slot, watcher);
        };
        slot.Watcher = watcher;
        try
        {
            watcher.Start();
        }
        catch (Exception ex)
        {
            AppLog.Warn("HidWatcher", $"{filter.UsagePage:X4}/{filter.Usage:X4} could not start: {ex.Message}");
            ScheduleRestart(slot, watcher);
        }
    }

    /// <summary>Recreates an aborted watcher after 5 s, doubling up to 5 min while it keeps failing.</summary>
    private void ScheduleRestart(Slot slot, DeviceWatcher failed)
    {
        TimeSpan delay;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(slot.Watcher, failed)) return;
            delay = TimeSpan.FromTicks(Math.Min(MaxRestartDelay.Ticks, FirstRestartDelay.Ticks << Math.Min(slot.Failures, 10)));
            slot.Failures++;
        }
        AppLog.Warn("HidWatcher", $"{slot.Filter.UsagePage:X4}/{slot.Filter.Usage:X4} restarting in {delay.TotalSeconds:0} s");
        _ = Task.Delay(delay).ContinueWith(_ =>
        {
            lock (_gate)
            {
                if (_disposed || !ReferenceEquals(slot.Watcher, failed)) return;
                StartWatcher(slot);
            }
        }, TaskScheduler.Default);
    }

    private void Report(string path, bool arrived)
    {
        if (_disposed || !_filters.Any(f => f.Matches(path))) return;
        try
        {
            Changed?.Invoke(this, new HidDeviceChange(path, arrived));
        }
        catch (Exception ex)
        {
            AppLog.Error("HidWatcher", $"Handler failed: {ex}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var slot in _slots)
            {
                if (slot.Watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    slot.Watcher.Stop();
            }
            _slots.Clear();
        }
    }

    /// <summary>The current watcher of one usage page / usage, and the collections it has seen.</summary>
    private sealed class Slot(HidDeviceFilter filter)
    {
        public HidDeviceFilter Filter { get; } = filter;
        public DeviceWatcher? Watcher { get; set; }
        public HashSet<string> Present { get; set; } = [];
        /// <summary>Restarts in a row without a completed enumeration; drives the backoff. Under the gate.</summary>
        public int Failures { get; set; }

        public HashSet<string> SnapshotPresent()
        {
            var present = Present;
            lock (present) return new HashSet<string>(present, StringComparer.OrdinalIgnoreCase);
        }
    }
}
