namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Presence cache: which collections of the table are plugged in. Finding them lists the present HID collections
/// (<see cref="Infrastructure.Hid.HidInterfaces"/>, once per collection filter), the only work of a poll with no table
/// device present: cheap, but not needed at all while watching. The arrival watcher already reports
/// every collection that comes or goes, so the paths found by one scan stay valid until it reports a change:
/// polls then read the known paths without enumerating, and with none present a poll does no I/O at all.
/// <para>
/// A full scan still runs: on the first read; after any arrival / removal / ended listener / collection that
/// failed to open; for <see cref="PresenceSettleTime"/> after such a change (a collection may show up in
/// the enumeration a moment after its arrival notification); when <see cref="RescanOnNextRead"/> asks for it
/// (manual refresh, resume from sleep, session unlock); and at least every <see cref="FullScanInterval"/>,
/// in case the watcher missed something (it was stopped by Windows, or the PC slept through a change).
/// Without watching nothing is cached.
/// </para>
/// </summary>
internal partial class HidProtocolReader
{
    /// <summary>Longest time a scan result is trusted, even when no change was reported.</summary>
    public static readonly TimeSpan FullScanInterval = TimeSpan.FromMinutes(5);

    /// <summary>Scans this soon after a change are not cached, so a collection that enumerates late is still found.</summary>
    public static readonly TimeSpan PresenceSettleTime = TimeSpan.FromSeconds(10);

    private readonly Lock _presenceGate = new();
    /// <summary>Paths found per entry of <c>_collections</c> by the last full scan; null: scan again.</summary>
    private IReadOnlyList<string>[]? _knownPaths;
    private DateTimeOffset _knownPathsAt;
    private DateTimeOffset _lastPresenceChange = DateTimeOffset.MinValue;
    /// <summary>Bumped by every invalidation; a scan that overlapped one does not store its result.</summary>
    private long _presenceGeneration;

    /// <summary>Number of full scans (one enumeration per collection filter each); for tests and diagnostics.</summary>
    internal int FullScanCount { get; private set; }

    /// <summary>The next read enumerates the collections again instead of trusting the cached paths.</summary>
    public void RescanOnNextRead() => ForgetPresence(isChange: false);

    /// <summary>
    /// The cached paths for every collection, or a fresh enumeration (stored when watching and nothing
    /// changed meanwhile).
    /// </summary>
    private async Task<IReadOnlyList<string>[]> FindPresentAsync()
    {
        long generation;
        DateTimeOffset now = _time.GetUtcNow();
        lock (_presenceGate)
        {
            if (_knownPaths is { } known && now - _knownPathsAt < FullScanInterval) return known;
            _knownPaths = null;
            generation = _presenceGeneration;
            FullScanCount++;
        }

        var found = await Task.WhenAll(_collections.Select(c => _transport.FindAsync(c.Filter))).ConfigureAwait(false);

        bool watching = Volatile.Read(ref _arrivals) is not null;
        lock (_presenceGate)
        {
            if (watching && generation == _presenceGeneration && now - _lastPresenceChange >= PresenceSettleTime)
            {
                _knownPaths = found;
                _knownPathsAt = now;
            }
        }
        return found;
    }

    /// <param name="isChange">A device came or went (starts the settle time), rather than a request to look again.</param>
    private void ForgetPresence(bool isChange)
    {
        lock (_presenceGate)
        {
            _knownPaths = null;
            _presenceGeneration++;
            if (isChange) _lastPresenceChange = _time.GetUtcNow();
        }
    }
}
