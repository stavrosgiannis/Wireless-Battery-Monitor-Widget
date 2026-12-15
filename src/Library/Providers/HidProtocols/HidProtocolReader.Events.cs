using System.Collections.Concurrent;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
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
    /// <summary>Per path: the fingerprint of the last reply to each query, by query index.</summary>
    private readonly ConcurrentDictionary<string, byte[][]> _lastReplies = new(StringComparer.OrdinalIgnoreCase);
    private IDisposable? _arrivals;

    public TimeSpan SafetyPollInterval { get; }

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        lock (_watchGate)
        {
            if (_arrivals is not null) return;
            _arrivals = _transport.WatchArrivals(Filters, change =>
            {
                ForgetPresence(isChange: true);
                Raise(new ReaderEvent.RefreshRequested(
                    $"HID {(change.Arrived ? "arrival" : "removal")} {HidPath.ProductId(change.Path):X4}", HidChangeDelay));
            });
        }
        ForgetPresence(isChange: false); // nothing was watched before: what was found then may be stale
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
        ForgetPresence(isChange: false); // changes are no longer reported
    }

    /// <summary>Per path: how many reads of it are under way (normally 0 or 1).</summary>
    private readonly ConcurrentDictionary<string, int> _readsInProgress = new(StringComparer.OrdinalIgnoreCase);

    private void BeginRead(string path) => _readsInProgress.AddOrUpdate(path, 1, (_, n) => n + 1);

    private void EndRead(string path)
    {
        if (_readsInProgress.AddOrUpdate(path, 0, (_, n) => n - 1) <= 0)
            _readsInProgress.TryRemove(new KeyValuePair<string, int>(path, 0));
    }

    private void RememberReplies(string path, IHidBatteryProtocol protocol, DeviceDescriptor device, IReadOnlyList<byte[]> replies) =>
        _lastReplies[path] = [.. replies.Select(r => protocol.Fingerprint(device, r))];

    /// <summary>Opens a listener for every newly present collection and closes the ones that went away.</summary>
    private void SyncListeners(IReadOnlyList<(string Path, DeviceDescriptor Device)> present)
    {
        lock (_watchGate)
        {
            if (_arrivals is null) return; // not watching
            // Feature-only devices (mice, keyboards) can't be listened to: Windows keeps their input reports.
            // Streaming devices (game controllers) would wake a listener hundreds of times a second: they are polled.
            foreach (var (path, device) in present.Where(p => !_listeners.ContainsKey(p.Path) && NeedsListener(p.Device)))
            {
                IDisposable? listener = null;
                listener = _transport.Listen(path, report => OnReport(path, device, report), () =>
                {
                    if (listener is not null) _listeners.TryRemove(new KeyValuePair<string, IDisposable>(path, listener));
                    _lastReplies.TryRemove(path, out _);
                    ForgetPresence(isChange: true);
                    Raise(new ReaderEvent.RefreshRequested("collection lost", HidChangeDelay)); // ~2 s before PnP
                });
                if (listener is not null) _listeners[path] = listener;
            }
            foreach (string gone in _listeners.Keys.Where(k => !present.Any(p => string.Equals(p.Path, k, StringComparison.OrdinalIgnoreCase))).ToList())
                if (_listeners.TryRemove(gone, out var listener)) listener.Dispose();
        }
    }

    private bool NeedsListener(DeviceDescriptor device)
    {
        var queries = _protocols[device.Protocol].Queries(device);
        return OpenModeOf(queries) == HidOpenMode.ReadWrite && !queries.All(q => q.Kind == HidQueryKind.Input);
    }

    private void OnReport(string path, DeviceDescriptor device, byte[] raw)
    {
        var protocol = _protocols[device.Protocol];
        var report = HidReport.Normalize(raw);
        var queries = protocol.Queries(device);
        int index = Enumerable.Range(0, queries.Count).FirstOrDefault(i => queries[i].IsReply(report), -1);
        if (index >= 0)
        {
            // Our own read of this path is under way: its listener sees the replies to our queries too, before
            // the read has stored their fingerprints. The read reports whatever they say; no second read.
            if (_readsInProgress.ContainsKey(path)) return;
            // Usually the answer to our own query, already known; the vendor software's queries may bring news.
            if (_lastReplies.TryGetValue(path, out var last) && index < last.Length
                && last[index].SequenceEqual(protocol.Fingerprint(device, report)))
                return;
            Raise(new ReaderEvent.RefreshRequested("reply with new values", ReportDelay));
            return;
        }

        if (protocol.IsOtherReply(device, report)) return;
        Raise(new ReaderEvent.RefreshRequested(
            $"unsolicited report {Convert.ToHexString(raw, 0, Math.Min(raw.Length, 16))}", ReportDelay));
    }

    private void Raise(ReaderEvent e)
    {
        try
        {
            Changed?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            AppLog.Error(Info.Id, $"Event handler failed: {ex}");
        }
    }
}
