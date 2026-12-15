using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// Which horizontal ranges of each taskbar the shell's own buttons take (Start, Search, apps, tray, clock, …).
/// Scans run through UI Automation on a background thread (a scan takes some 30–60 ms of waiting on
/// Explorer), one at a time; results are cached per taskbar and applied on the UI thread, which is told
/// when something changed. Nothing runs unless <see cref="Refresh"/> is called. If UI Automation is not
/// available, <see cref="Get"/> stays null and the pill is only kept inside the taskbar.
/// </summary>
internal sealed class TaskbarOccupancy : IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private readonly Action _onChanged;
    private readonly Dictionary<nint, PixelRange[]> _occupied = [];
    private TaskbarButtonScanner? _scanner; // used by one scan at a time, on a pool thread
    private List<Taskbar>? _queued;         // asked for while a scan was running
    private bool _isScanning;
    private bool _isUnavailable;
    private bool _isDisposed;

    /// <param name="onChanged">Called on the UI thread when a taskbar's occupied ranges changed.</param>
    public TaskbarOccupancy(DispatcherQueue dispatcher, Action onChanged)
    {
        _dispatcher = dispatcher;
        _onChanged = onChanged;
    }

    /// <summary>The occupied ranges of a taskbar, sorted; null until it was scanned (or if scanning fails).</summary>
    public IReadOnlyList<PixelRange>? Get(nint taskbar) => _occupied.TryGetValue(taskbar, out var ranges) ? ranges : null;

    /// <summary>Scans these taskbars in the background (UI thread only). A request during a scan runs after it.</summary>
    public void Refresh(IEnumerable<Taskbar> taskbars)
    {
        if (_isDisposed || _isUnavailable) return;
        var visible = taskbars.Where(t => t.IsVisible).ToList();
        if (visible.Count == 0) return;
        if (_isScanning)
        {
            _queued = visible;
            return;
        }

        _isScanning = true;
        Task.Run(() => Scan(visible)).ContinueWith(
            scan => _dispatcher.TryEnqueue(() => Apply(scan.Result)),
            TaskScheduler.Default);
    }

    /// <summary>Background: the button ranges per taskbar; a taskbar that could not be read is left out.</summary>
    private Dictionary<nint, PixelRange[]>? Scan(List<Taskbar> taskbars)
    {
        try
        {
            _scanner ??= new TaskbarButtonScanner();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Taskbar", $"UI Automation unavailable, pill placement ignores taskbar buttons: {ex.Message}");
            return null;
        }

        var result = new Dictionary<nint, PixelRange[]>();
        foreach (var taskbar in taskbars)
        {
            try
            {
                var b = taskbar.Bounds;
                result[taskbar.Hwnd] = _scanner.ScanButtons(taskbar.Hwnd)
                    .Where(r => r.Bottom > b.Top && r.Top < b.Bottom && r.Right > b.Left && r.Left < b.Right)
                    .Select(r => new PixelRange(r.Left, r.Right))
                    .OrderBy(r => r.Left)
                    .ToArray();
            }
            catch (Exception ex)
            {
                AppLog.Warn("Taskbar", $"Scanning taskbar {taskbar.Hwnd} failed: {ex.Message}");
            }
        }
        return result;
    }

    private void Apply(Dictionary<nint, PixelRange[]>? scanned)
    {
        _isScanning = false;
        if (_isDisposed)
        {
            DisposeScanner();
            return;
        }
        if (scanned is null)
        {
            _isUnavailable = true;
            return;
        }

        bool changed = false;
        foreach (var (taskbar, ranges) in scanned)
        {
            if (_occupied.TryGetValue(taskbar, out var old) && old.AsSpan().SequenceEqual(ranges)) continue;
            _occupied[taskbar] = ranges;
            changed = true;
        }

        if (_queued is { } queued)
        {
            _queued = null;
            Refresh(queued);
        }
        if (changed) _onChanged();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        if (!_isScanning) DisposeScanner(); // else after the running scan (Apply)
    }

    private void DisposeScanner()
    {
        _scanner?.Dispose();
        _scanner = null;
    }
}
