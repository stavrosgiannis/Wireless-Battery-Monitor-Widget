using System.Collections.Concurrent;
using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// Event side of the reader: HID arrival / removal of a base station → debounced read; and a listener on
/// the status collection. The station was not seen to push anything on its own (headset level, charging
/// and slot changes only show up when asked), so the poll stays short. The listener still re-reads on any
/// unsolicited report, and on a status reply to someone else's query (SteelSeries GG) that differs from
/// ours, so a push would be picked up the moment one is sent.
/// </summary>
internal sealed partial class SteelSeriesBatteryReader
{
    private static readonly TimeSpan HidChangeDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ReportDelay = TimeSpan.FromMilliseconds(300);

    private readonly Lock _watchGate = new();
    private readonly ConcurrentDictionary<string, HidInputListener> _listeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte[]> _lastStatus = new(StringComparer.OrdinalIgnoreCase);
    private HidDeviceWatcher? _hidWatcher;

    /// <summary>Short, because the station does not announce changes (see above).</summary>
    public TimeSpan SafetyPollInterval { get; } = TimeSpan.FromSeconds(30);

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        lock (_watchGate)
        {
            if (_hidWatcher is not null) return;
            _hidWatcher = new HidDeviceWatcher(SteelSeriesDevices.NovaProStatus);
            _hidWatcher.Changed += (_, change) => Raise(new ReaderEvent.RefreshRequested(
                $"HID {(change.Arrived ? "arrival" : "removal")} {HidPath.ProductId(change.Path):X4}", HidChangeDelay));
            _hidWatcher.Start();
        }
    }

    public void StopWatching()
    {
        lock (_watchGate)
        {
            _hidWatcher?.Dispose();
            _hidWatcher = null;
            foreach (var path in _listeners.Keys.ToList())
                if (_listeners.TryRemove(path, out var listener)) listener.Dispose();
        }
    }

    /// <summary>The fields that matter: headset level, slot level, headset state.</summary>
    private void RememberStatus(string path, byte[] status) =>
        _lastStatus[path] = [status[LevelOffset], status[SpareLevelOffset], status[StateOffset]];

    private void SyncListeners(IReadOnlyList<string> paths)
    {
        lock (_watchGate)
        {
            if (_hidWatcher is null) return; // not watching
            foreach (string path in paths.Where(p => !_listeners.ContainsKey(p)))
            {
                var listener = HidInputListener.Start(path, report => OnReport(path, report), ended =>
                {
                    _listeners.TryRemove(new KeyValuePair<string, HidInputListener>(path, ended));
                    _lastStatus.TryRemove(path, out _);
                    Raise(new ReaderEvent.RefreshRequested("status collection lost", HidChangeDelay)); // ~2 s before PnP
                });
                if (listener is not null) _listeners[path] = listener;
            }
            foreach (string gone in _listeners.Keys.Where(k => !paths.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
                if (_listeners.TryRemove(gone, out var listener)) listener.Dispose();
        }
    }

    private void OnReport(string path, byte[] report)
    {
        bool isStatus = report.Length > StateOffset && report[0] == StatusRequestId && report[1] == StatusCommand;
        if (isStatus)
        {
            // Usually the answer to our own query, already known; GG's queries may bring news.
            if (_lastStatus.TryGetValue(path, out var last)
                && last.SequenceEqual(new[] { report[LevelOffset], report[SpareLevelOffset], report[StateOffset] }))
                return;
            Raise(new ReaderEvent.RefreshRequested("status reply with new values", ReportDelay));
            return;
        }

        if (report.Length > 1 && report[0] == StatusRequestId) return; // answer to another query (GG)
        Raise(new ReaderEvent.RefreshRequested(
            $"unsolicited report {Convert.ToHexString(report, 0, Math.Min(report.Length, 16))}", ReportDelay));
    }

    private void Raise(ReaderEvent e)
    {
        try
        {
            Changed?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SteelSeries] Event handler failed: {ex}");
        }
    }
}
