using System.Globalization;
using System.Text;
using Wireless_Battery_Monitor_Widget.Catalog;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>
/// <c>QueryTestButton</c>: runs every table-driven device table once (only on the user's button press) and
/// writes down, per present device, the queries sent, the reports that came back and what the app made of
/// them. That is what a developer needs to confirm or fix a model. Only the protocols' own read-only queries
/// are sent (the ones in DeviceTableTests.KnownQueries). No paths or serial numbers: devices are named by
/// vendor / product id and collection.
/// </summary>
internal static class BatteryQueryTest
{
    private const int MaxBytesShown = 24;
    private const int MaxReportsPerDevice = 12;

    public static async Task<string> RunAsync(IHidTransport transport, CancellationToken token, TimeSpan? replyTimeout = null)
    {
        var text = new StringBuilder("Battery query test (read-only queries, on request):\n");
        bool any = false;
        foreach (var (vendor, devices, protocols) in DeviceCatalog.HidTables)
        {
            var recorder = new RecordingTransport(transport);
            var reader = new HidProtocolReader(new ProviderInfo($"test-{vendor}", vendor),
                devices, protocols, recorder, TimeSpan.FromMinutes(1), replyTimeout);
            IReadOnlyList<WirelessDevice> read;
            try
            {
                read = await reader.ReadAllAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"- {vendor}: failed ({ex.GetType().Name})");
                continue;
            }

            foreach (var (path, log) in recorder.Logs)
            {
                any = true;
                var entry = devices.FirstOrDefault(d => d.ProductId == HidPath.ProductId(path) && log.Collection == (d.UsagePage, d.Usage));
                string name = entry?.Name ?? "?";
                string support = entry is null ? "" : $" · {entry.Support.ToString().ToLowerInvariant()}";
                text.AppendLine(CultureInfo.InvariantCulture, $"- {name} · {HidPath.VendorId(path):X4}:{HidPath.ProductId(path):X4} · usage {log.Collection.Page:X4}:{log.Collection.Usage:X4} · {entry?.Protocol}{support}");
                if (!log.Opened) text.AppendLine("  could not be opened");
                foreach (string line in log.Lines.Take(MaxReportsPerDevice)) text.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
                if (log.Lines.Count > MaxReportsPerDevice) text.AppendLine(CultureInfo.InvariantCulture, $"  … {log.Lines.Count - MaxReportsPerDevice} more");
                var result = read.FirstOrDefault(d => string.Equals(d.Id, path, StringComparison.OrdinalIgnoreCase));
                text.AppendLine("  result: " + (result?.Battery is { } b
                    ? $"{b.Percent}%" + (b.IsCharging is { } c ? (c ? ", charging" : ", not charging") : "")
                    : "no reading (off, asleep, out of range or not understood)"));
            }
        }
        if (!any) text.AppendLine("- no device of the device tables is connected");
        return text.ToString();
    }

    /// <summary>Hex of the first bytes of a report.</summary>
    internal static string Hex(ReadOnlySpan<byte> report) =>
        Convert.ToHexString(report[..Math.Min(report.Length, MaxBytesShown)]) + (report.Length > MaxBytesShown ? "…" : "");

    private sealed class DeviceLog((ushort Page, ushort Usage) collection)
    {
        public (ushort Page, ushort Usage) Collection { get; } = collection;
        public bool Opened { get; set; }
        public List<string> Lines { get; } = [];

        public void Add(string line)
        {
            lock (Lines) Lines.Add(line);
        }
    }

    /// <summary>
    /// Passes everything to the real transport and writes down what goes out and comes back, per path. The
    /// reader finds and opens collections in parallel, hence the locks.
    /// </summary>
    private sealed class RecordingTransport(IHidTransport inner) : IHidTransport
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (ushort, ushort)> _collections = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Path, DeviceLog Log)> _logs = [];

        /// <summary>Sorted by path: a stable order, unlike the order in which the parallel reads opened them.</summary>
        public List<(string Path, DeviceLog Log)> Logs
        {
            get
            {
                lock (_logs) return [.. _logs.OrderBy(l => l.Path, StringComparer.OrdinalIgnoreCase)];
            }
        }

        public async Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter)
        {
            var paths = await inner.FindAsync(filter).ConfigureAwait(false);
            foreach (string path in paths) _collections[path] = (filter.UsagePage, filter.Usage);
            return paths;
        }

        public IHidConnection? TryOpen(string path, HidOpenMode mode = HidOpenMode.ReadWrite)
        {
            var log = new DeviceLog(_collections.GetValueOrDefault(path));
            lock (_logs) _logs.Add((path, log));
            var connection = inner.TryOpen(path, mode);
            log.Opened = connection is not null;
            return connection is null ? null : new RecordingConnection(connection, log);
        }

        public IDisposable WatchArrivals(IReadOnlyList<HidDeviceFilter> filters, Action<HidDeviceChange> onChange) => new Nothing();

        public IDisposable? Listen(string path, Action<byte[]> onReport, Action onEnded) => null;

        private sealed class Nothing : IDisposable
        {
            public void Dispose() { }
        }
    }

    private sealed class RecordingConnection(IHidConnection inner, DeviceLog log) : IHidConnection
    {
        public string Path => inner.Path;

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken token)
        {
            log.Add("sent " + Hex(report.Span));
            return inner.WriteAsync(report, token);
        }

        public async Task<byte[]> ReadAsync(CancellationToken token)
        {
            var report = await inner.ReadAsync(token).ConfigureAwait(false);
            log.Add("got  " + Hex(report));
            return report;
        }

        public Task SetFeatureAsync(ReadOnlyMemory<byte> report, CancellationToken token)
        {
            log.Add("set feature " + Hex(report.Span));
            return inner.SetFeatureAsync(report, token);
        }

        public async Task<byte[]> GetFeatureAsync(byte reportId, CancellationToken token)
        {
            var report = await inner.GetFeatureAsync(reportId, token).ConfigureAwait(false);
            log.Add("got feature " + Hex(report));
            return report;
        }

        public async Task<byte[]> GetInputReportAsync(byte reportId, CancellationToken token)
        {
            var report = await inner.GetInputReportAsync(reportId, token).ConfigureAwait(false);
            if (report.Skip(1).Any(b => b != 0)) log.Add("got input " + Hex(report)); // empty polls are noise
            return report;
        }

        public void Dispose() => inner.Dispose();
    }
}
