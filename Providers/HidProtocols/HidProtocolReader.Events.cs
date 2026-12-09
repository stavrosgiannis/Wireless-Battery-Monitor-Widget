using System.Collections.Concurrent;
using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Event side of the reader: HID arrival / removal of a table device → debounced read; and a listener on
/// every present collection. A listener re-reads on any unsolicited report, and on a status reply to
/// someone else's query (the vendor's software) that differs from the last one we read, so a device that
/// pushes changes is picked up at once. Answers to other queries are ignored.
/// </summary>
internal partial class HidProtocolReader
{
    public static readonly TimeSpan HidChangeDelay = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan ReportDelay = TimeSpan.FromMilliseconds(300);

    private readonly Lock _watchGate = new();
    private readonly ConcurrentDictionary<string, IDisposable> _listeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte[]> _lastStatus = new(StringComparer.OrdinalIgnoreCase);
    private IDisposable? _arrivals;

    public TimeSpan SafetyPollInterval { get; }

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        lock (_watchGate)
        {
            if (_arrivals is not null) return;
            _arrivals = _transport.WatchArrivals(Filters, change => Raise(new ReaderEvent.RefreshRequested(
                $"HID {(change.Arrived ? "arrival" : "removal")} {HidPath.ProductId(change.Path):X4}", HidChangeDelay)));
        }
    }

    public void StopWatching()
    {
        lock (_watchGate)
        {
            _arrivals?.Dispose();
            _arrivals = null;
            foreach (var path in _listeners.Keys.ToList())
                if (_listeners.TryRemove(path, out var listener)) listener.Dispose();
        }
    }

    private void RememberStatus(string path, byte[] fingerprint) => _lastStatus[path] = fingerprint;

    /// <summary>Opens a listener for every newly present collection and closes the ones that went away.</summary>
    private void SyncListeners(IReadOnlyList<(string Path, DeviceDescriptor Device)> present)
    {
        lock (_watchGate)
        {
            if (_arrivals is null) return; // not watching
            foreach (var (path, device) in present.Where(p => !_listeners.ContainsKey(p.Path)))
            {
                IDisposable? listener = null;
                listener = _transport.Listen(path, report => OnReport(path, device, report), () =>
                {
                    if (listener is not null) _listeners.TryRemove(new KeyValuePair<string, IDisposable>(path, listener));
                    _lastStatus.TryRemove(path, out _);
                    Raise(new ReaderEvent.RefreshRequested("collection lost", HidChangeDelay)); // ~2 s before PnP
                });
                if (listener is not null) _listeners[path] = listener;
            }
            foreach (string gone in _listeners.Keys.Where(k => !present.Any(p => string.Equals(p.Path, k, StringComparison.OrdinalIgnoreCase))).ToList())
                if (_listeners.TryRemove(gone, out var listener)) listener.Dispose();
        }
    }

    private void OnReport(string path, DeviceDescriptor device, byte[] report)
    {
        var protocol = _protocols[device.Protocol];
        if (protocol.IsStatusReply(device, report))
        {
            // Usually the answer to our own query, already known; the vendor software's queries may bring news.
            if (_lastStatus.TryGetValue(path, out var last) && last.SequenceEqual(protocol.Fingerprint(device, report)))
                return;
            Raise(new ReaderEvent.RefreshRequested("status reply with new values", ReportDelay));
            return;
        }

        if (protocol.IsOtherReply(device, report)) return;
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
            Debug.WriteLine($"[{Info.Id}] Event handler failed: {ex}");
        }
    }
}
