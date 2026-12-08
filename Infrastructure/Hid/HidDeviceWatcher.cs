using System.Diagnostics;
using Windows.Devices.Enumeration;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>A matching HID collection appeared (device plugged in, receiver paired) or went away.</summary>
internal sealed record HidDeviceChange(string Path, bool Arrived);

/// <summary>
/// Reports HID collections that match one of the given filters as they arrive or leave. Built on
/// <see cref="DeviceWatcher"/>: Windows pushes PnP interface notifications, so an idle watcher costs no CPU.
/// The initial enumeration is not reported; callers read the present devices themselves at start.
/// </summary>
internal sealed class HidDeviceWatcher : IDisposable
{
    private readonly HidDeviceFilter[] _filters;
    private readonly List<DeviceWatcher> _watchers = [];
    private readonly Lock _gate = new();
    private bool _disposed;

    public HidDeviceWatcher(params HidDeviceFilter[] filters) => _filters = filters;

    /// <summary>Raised on a background thread.</summary>
    public event EventHandler<HidDeviceChange>? Changed;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _watchers.Count > 0) return;
            // One watcher per usage page / usage; vendor and product ids are checked on the path.
            foreach (var filter in _filters.DistinctBy(f => (f.UsagePage, f.Usage)))
            {
                string selector = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(filter.UsagePage, filter.Usage);
                var watcher = DeviceInformation.CreateWatcher(selector);
                bool enumerated = false;
                watcher.Added += (_, info) => { if (enumerated) Report(info.Id, arrived: true); };
                watcher.Removed += (_, update) => Report(update.Id, arrived: false);
                watcher.Updated += (_, _) => { }; // required for Removed to be raised
                watcher.EnumerationCompleted += (_, _) => enumerated = true;
                watcher.Stopped += (_, _) => Debug.WriteLine($"[HidWatcher] {filter.UsagePage:X4}/{filter.Usage:X4} stopped");
                watcher.Start();
                _watchers.Add(watcher);
            }
        }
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
            Debug.WriteLine($"[HidWatcher] Handler failed: {ex}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var watcher in _watchers)
            {
                if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    watcher.Stop();
            }
            _watchers.Clear();
        }
    }
}
