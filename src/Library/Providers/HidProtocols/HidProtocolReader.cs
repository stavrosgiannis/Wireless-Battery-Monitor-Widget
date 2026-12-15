using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Reads every device of a vendor's device table: finds the collections, sends each one its protocol's
/// status request and decodes the reply. One reader serves any number of table-driven protocols; a vendor
/// only supplies the table and its <see cref="IHidBatteryProtocol"/>s. The event side
/// (HidProtocolReader.Events.cs) watches arrivals and listens to the collections.
/// </summary>
internal partial class HidProtocolReader : IWatchingBatteryReader
{
    public static readonly TimeSpan DefaultReplyTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly IHidTransport _transport;
    private readonly TimeProvider _time;
    private readonly TimeSpan _replyTimeout;
    private readonly IReadOnlyDictionary<string, IHidBatteryProtocol> _protocols;
    private readonly IReadOnlyList<(HidDeviceFilter Filter, IReadOnlyList<DeviceDescriptor> Devices)> _collections;

    /// <param name="devices">The device table.</param>
    /// <param name="protocols">A protocol for every <see cref="DeviceDescriptor.Protocol"/> in the table.</param>
    /// <param name="safetyPollInterval">How often to read while watching (short for devices that push nothing).</param>
    /// <param name="time">Clock for the reply timeout; the system clock by default.</param>
    public HidProtocolReader(ProviderInfo info, IReadOnlyList<DeviceDescriptor> devices,
        IEnumerable<IHidBatteryProtocol> protocols, IHidTransport transport, TimeSpan safetyPollInterval,
        TimeSpan? replyTimeout = null, TimeProvider? time = null)
    {
        Info = info;
        _transport = transport;
        _time = time ?? TimeProvider.System;
        _replyTimeout = replyTimeout ?? DefaultReplyTimeout;
        SafetyPollInterval = safetyPollInterval;
        _protocols = protocols.ToDictionary(p => p.Id, StringComparer.Ordinal);
        if (devices.FirstOrDefault(d => !_protocols.ContainsKey(d.Protocol)) is { } orphan)
            throw new ArgumentException($"No protocol \"{orphan.Protocol}\" for {orphan.Name}.", nameof(protocols));
        _collections = CollectionsOf(devices);
    }

    public ProviderInfo Info { get; }

    /// <summary>One filter per vendor id and collection, holding the product ids of the table entries.</summary>
    public IReadOnlyList<HidDeviceFilter> Filters => [.. _collections.Select(c => c.Filter)];

    public static IReadOnlyList<(HidDeviceFilter, IReadOnlyList<DeviceDescriptor>)> CollectionsOf(IReadOnlyList<DeviceDescriptor> devices) =>
        [.. devices
            .GroupBy(d => (d.VendorId, d.UsagePage, d.Usage))
            .Select(g => (new HidDeviceFilter(g.Key.VendorId, g.Key.UsagePage, g.Key.Usage, [.. g.Select(d => d.ProductId).Distinct()]),
                (IReadOnlyList<DeviceDescriptor>)[.. g]))];

    public static readonly TimeSpan FeatureRetryDelay = TimeSpan.FromMilliseconds(10);

    /// <summary>Last reading per path, for protocols that <see cref="IHidBatteryProtocol.KeepLastWhenSilent"/>.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WirelessDevice> _lastDevices = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token) => ReadAllAsync(_ => { }, token);

    /// <summary>
    /// Finds the collections of every table group at once (or takes them from the presence cache, see
    /// HidProtocolReader.Presence.cs) and then reads all present devices at once (each
    /// collection is its own handle), so one device that is slow to answer or never does (up to the reply
    /// timeout) doesn't hold back the others. <paramref name="found"/> gets each device as soon as it is read.
    /// </summary>
    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(Action<WirelessDevice> found, CancellationToken token)
    {
        var paths = await FindPresentAsync().ConfigureAwait(false);
        var present = new List<(string Path, DeviceDescriptor Device)>();
        for (int i = 0; i < _collections.Count; i++)
            foreach (string path in paths[i])
                if (Describe(_collections[i].Devices, path) is { } device) present.Add((path, device));

        var reads = await Task.WhenAll(present.Select(p => ReadAndReportAsync(p.Path, p.Device, found, token)))
            .ConfigureAwait(false);
        var result = reads.OfType<WirelessDevice>().ToList();

        foreach (string gone in _lastDevices.Keys.Where(k => !present.Any(p => string.Equals(p.Path, k, StringComparison.OrdinalIgnoreCase))).ToList())
            _lastDevices.TryRemove(gone, out _);
        SyncListeners(present);
        return WithoutReceiverTwins(result);
    }

    private async Task<WirelessDevice?> ReadAndReportAsync(string path, DeviceDescriptor device,
        Action<WirelessDevice> found, CancellationToken token)
    {
        // Runs synchronously only up to the first wait for the device (feature calls run on the pool), so
        // the reads of all devices are under way at once.
        var read = await ReadOneAsync(path, device, token).ConfigureAwait(false);
        if (read is not null) found(read);
        return read;
    }

    /// <summary>
    /// A wireless device on its charging cable can also be seen through its receiver, under the same name. The
    /// cable reading is the current one, so the receiver's is dropped.
    /// </summary>
    internal static IReadOnlyList<WirelessDevice> WithoutReceiverTwins(List<WirelessDevice> devices)
    {
        var cabled = devices.Where(d => d.Connection == ConnectionType.UsbCable).Select(d => (d.Kind, d.Name)).ToHashSet();
        return cabled.Count == 0 ? devices
            : [.. devices.Where(d => d.Connection == ConnectionType.UsbCable || !cabled.Contains((d.Kind, d.Name)))];
    }

    private async Task<WirelessDevice?> ReadOneAsync(string path, DeviceDescriptor device, CancellationToken token)
    {
        var protocol = _protocols[device.Protocol];
        var queries = protocol.Queries(device);
        BeginRead(path);
        try
        {
            using var connection = _transport.TryOpen(path, OpenModeOf(queries));
            if (connection is null)
            {
                ForgetPresence(isChange: false); // maybe gone unnoticed: the next read looks again
                return null;
            }

            var replies = new List<byte[]>();
            foreach (var template in queries)
            {
                var query = template.For(replies);
                var reply = query.Kind switch
                {
                    HidQueryKind.Feature => await FeatureQueryAsync(connection, query, token).ConfigureAwait(false),
                    HidQueryKind.PolledInput => await PolledQueryAsync(connection, query, token).ConfigureAwait(false),
                    _ => await QueryAsync(connection, query, token).ConfigureAwait(false),
                };
                if (reply is null) return protocol.KeepLastWhenSilent ? _lastDevices.GetValueOrDefault(path) : null;
                replies.Add(reply);
                if (query.StopIf?.Invoke(reply) == true) break;
            }
            RememberReplies(path, protocol, device, replies);
            var read = protocol.ToDevice(device, path, replies);
            if (read is not null && device.Support == SupportLevel.Untested) read = read with { Unconfirmed = true };
            if (protocol.KeepLastWhenSilent)
            {
                if (read is null) _lastDevices.TryRemove(path, out _);
                else _lastDevices[path] = read;
            }
            return read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            AppLog.Warn(Info.Id, $"{path}: {ex.Message}");
            ForgetPresence(isChange: false);
            return null;
        }
        finally
        {
            EndRead(path);
        }
    }

    /// <summary>Feature-only protocols open the collection without read / write access (mouse and keyboard collections).</summary>
    private static HidOpenMode OpenModeOf(IReadOnlyList<HidQuery> queries) =>
        queries.Count > 0 && queries.All(q => q.Kind == HidQueryKind.Feature) ? HidOpenMode.FeaturesOnly : HidOpenMode.ReadWrite;

    /// <summary>
    /// Sends one output-report query (nothing for <see cref="HidQueryKind.Input"/>) and waits for its reply
    /// (normalized); null when none comes in time.
    /// </summary>
    private async Task<byte[]?> QueryAsync(IHidConnection connection, HidQuery query, CancellationToken token)
    {
        using var timeout = new CancellationTokenSource(_replyTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try
        {
            if (query.Kind != HidQueryKind.Input) await connection.WriteAsync(query.Request, linked.Token).ConfigureAwait(false);
            while (true)
            {
                var report = HidReport.Normalize(await connection.ReadAsync(linked.Token).ConfigureAwait(false));
                if (query.IsReply(report)) return report;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // no reply in time
        }
    }

    /// <summary>
    /// Sets the request as a feature report, waits <see cref="HidQuery.ReplyDelay"/> and gets the reply (normalized);
    /// asks again up to <see cref="HidQuery.Tries"/> times while the reply is not a final one (busy, asleep).
    /// </summary>
    private async Task<byte[]?> FeatureQueryAsync(IHidConnection connection, HidQuery query, CancellationToken token)
    {
        for (int attempt = 1; attempt <= Math.Max(1, query.Tries); attempt++)
        {
            if (attempt > 1) await Task.Delay(FeatureRetryDelay, _time, token).ConfigureAwait(false);
            await connection.SetFeatureAsync(query.Request, token).ConfigureAwait(false);
            if (query.ReplyDelay > TimeSpan.Zero) await Task.Delay(query.ReplyDelay, _time, token).ConfigureAwait(false);
            var reply = HidReport.Normalize(await connection.GetFeatureAsync(query.Request[0], token).ConfigureAwait(false));
            if (query.IsReply(reply)) return reply;
        }
        return null;
    }

    /// <summary>Writes the request, then gets input reports until one is the reply (normalized); null after <see cref="HidQuery.Tries"/>.</summary>
    private async Task<byte[]?> PolledQueryAsync(IHidConnection connection, HidQuery query, CancellationToken token)
    {
        await connection.WriteAsync(query.Request, token).ConfigureAwait(false);
        for (int attempt = 0; attempt < Math.Max(1, query.Tries); attempt++)
        {
            await Task.Delay(query.ReplyDelay, _time, token).ConfigureAwait(false);
            var report = HidReport.Normalize(await connection.GetInputReportAsync(query.ReplyReportId, token).ConfigureAwait(false));
            if (query.IsReply(report)) return report;
        }
        return null;
    }

    /// <summary>The table entry for a path found with one collection's filter; null for an unknown product.</summary>
    private static DeviceDescriptor? Describe(IReadOnlyList<DeviceDescriptor> devices, string path) =>
        HidPath.ProductId(path) is ushort pid ? devices.FirstOrDefault(d => d.ProductId == pid) : null;
}
