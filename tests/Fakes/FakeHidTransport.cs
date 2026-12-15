using System.Threading.Channels;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>
/// HID transport without hardware: the test plugs in fake collections, decides what they answer and pushes
/// input reports to the listeners.
/// </summary>
internal sealed class FakeHidTransport : IHidTransport
{
    private readonly Dictionary<string, FakeHidCollection> _collections = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(IReadOnlyList<HidDeviceFilter> Filters, Action<HidDeviceChange> OnChange)> _watches = [];

    public List<FakeListener> Listeners { get; } = [];

    public int WatchCount => _watches.Count;

    /// <summary>Adds a present collection (not reported to watchers: use <see cref="Arrive"/> for that).</summary>
    public FakeHidCollection Add(string path, ushort usagePage, ushort usage)
    {
        var collection = new FakeHidCollection(path, usagePage, usage);
        _collections[path] = collection;
        return collection;
    }

    public FakeHidCollection Arrive(string path, ushort usagePage, ushort usage)
    {
        var collection = Add(path, usagePage, usage);
        foreach (var (filters, onChange) in _watches.ToList())
            if (filters.Any(f => f.Matches(path))) onChange(new HidDeviceChange(path, true));
        return collection;
    }

    public void Remove(string path)
    {
        _collections.Remove(path);
        foreach (var (filters, onChange) in _watches.ToList())
            if (filters.Any(f => f.Matches(path))) onChange(new HidDeviceChange(path, false));
    }

    /// <summary>Number of <see cref="FindAsync"/> calls (each one a PnP enumeration on Windows).</summary>
    public int FindCount;

    public Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter)
    {
        Interlocked.Increment(ref FindCount);
        return Task.FromResult<IReadOnlyList<string>>([.. _collections.Values
            .Where(c => c.UsagePage == filter.UsagePage && c.Usage == filter.Usage && filter.Matches(c.Path))
            .Select(c => c.Path)]);
    }

    public IHidConnection? TryOpen(string path, HidOpenMode mode = HidOpenMode.ReadWrite)
    {
        if (!_collections.TryGetValue(path, out var c) || !c.CanOpen) return null;
        c.OpenModes.Add(mode);
        c.OpenConnections++;
        return new FakeConnection(c);
    }

    public IDisposable WatchArrivals(IReadOnlyList<HidDeviceFilter> filters, Action<HidDeviceChange> onChange)
    {
        var entry = (filters, onChange);
        _watches.Add(entry);
        return new Disposer(() => _watches.Remove(entry));
    }

    public IDisposable? Listen(string path, Action<byte[]> onReport, Action onEnded)
    {
        if (!_collections.TryGetValue(path, out var c) || !c.CanOpen) return null;
        var listener = new FakeListener(path, onReport, onEnded);
        Listeners.Add(listener);
        return listener;
    }

    /// <summary>Hands <paramref name="report"/> to every open listener of <paramref name="path"/>.</summary>
    public void Push(string path, byte[] report)
    {
        foreach (var listener in Listeners.Where(l => l.Path == path && !l.Disposed).ToList()) listener.OnReport(report);
    }

    private sealed class Disposer(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    private sealed class FakeConnection : IHidConnection
    {
        private readonly FakeHidCollection _collection;
        private readonly Channel<byte[]> _input = Channel.CreateUnbounded<byte[]>();

        public FakeConnection(FakeHidCollection collection)
        {
            _collection = collection;
            foreach (var report in collection.Stream) _input.Writer.TryWrite(report);
        }

        public string Path => _collection.Path;

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken token)
        {
            if (_collection.WriteFailure is { } failure) throw failure;
            var request = report.ToArray();
            _collection.Requests.Add(request);
            foreach (var reply in _collection.Answer(request)) _input.Writer.TryWrite(reply);
            return Task.CompletedTask;
        }

        public async Task<byte[]> ReadAsync(CancellationToken token) => await _input.Reader.ReadAsync(token);

        private byte[]? _feature;

        public Task SetFeatureAsync(ReadOnlyMemory<byte> report, CancellationToken token)
        {
            if (_collection.WriteFailure is { } failure) throw failure;
            var request = report.ToArray();
            _collection.Requests.Add(request);
            _feature = _collection.FeatureAnswer(request);
            return Task.CompletedTask;
        }

        /// <summary>Hands out the queued answers of the last write one by one, then empty reports.</summary>
        public Task<byte[]> GetInputReportAsync(byte reportId, CancellationToken token) =>
            Task.FromResult(_input.Reader.TryRead(out var report) ? report : [reportId, .. new byte[63]]);

        public Task<byte[]> GetFeatureAsync(byte reportId, CancellationToken token) =>
            Task.FromResult(_feature ?? [reportId, .. new byte[_collection.FeatureReportLength - 1]]);

        public void Dispose() => _collection.OpenConnections--;
    }
}

/// <summary>One fake HID collection.</summary>
internal sealed class FakeHidCollection(string path, ushort usagePage, ushort usage)
{
    public string Path { get; } = path;

    public ushort UsagePage { get; } = usagePage;

    public ushort Usage { get; } = usage;

    public bool CanOpen { get; set; } = true;

    /// <summary>Thrown by a write (e.g. an <see cref="IOException"/> for a device that was just unplugged).</summary>
    public Exception? WriteFailure { get; set; }

    /// <summary>Input reports sent back for a request; none: the device never answers.</summary>
    public Func<byte[], IEnumerable<byte[]>> Answer { get; set; } = _ => [];

    /// <summary>Input reports the device sends on its own, queued on every new connection (a streaming game controller).</summary>
    public List<byte[]> Stream { get; } = [];

    /// <summary>Feature report fetched after a set feature request (report id first); null: an all-zero report.</summary>
    public Func<byte[], byte[]?> FeatureAnswer { get; set; } = _ => null;

    public int FeatureReportLength { get; set; } = 91;

    public List<byte[]> Requests { get; } = [];

    public List<HidOpenMode> OpenModes { get; } = [];

    public int OpenConnections;
}

/// <summary>A listener the reader opened; the test pushes reports or ends it.</summary>
internal sealed class FakeListener(string path, Action<byte[]> onReport, Action onEnded) : IDisposable
{
    public string Path { get; } = path;

    public bool Disposed { get; private set; }

    public void OnReport(byte[] report) => onReport(report);

    /// <summary>The device went away: the listener ends by itself.</summary>
    public void End()
    {
        Disposed = true;
        onEnded();
    }

    public void Dispose() => Disposed = true;
}
