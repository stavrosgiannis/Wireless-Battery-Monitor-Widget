using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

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

    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        var result = new List<WirelessDevice>();
        var present = new List<(string Path, DeviceDescriptor Device)>();
        foreach (var (filter, devices) in _collections)
        {
            foreach (string path in await _transport.FindAsync(filter).ConfigureAwait(false))
            {
                if (Describe(devices, path) is not { } device) continue;
                present.Add((path, device));
                if (await ReadOneAsync(path, device, token).ConfigureAwait(false) is { } read) result.Add(read);
            }
        }
        SyncListeners(present);
        return result;
    }

    private async Task<WirelessDevice?> ReadOneAsync(string path, DeviceDescriptor device, CancellationToken token)
    {
        var protocol = _protocols[device.Protocol];
        try
        {
            using var connection = _transport.TryOpen(path);
            if (connection is null) return null;

            var replies = new List<byte[]>();
            foreach (var query in protocol.Queries(device))
            {
                var reply = await QueryAsync(connection, query, token).ConfigureAwait(false);
                if (reply is null) return null;
                replies.Add(reply);
                if (query.StopIf?.Invoke(reply) == true) break;
            }
            RememberReplies(path, protocol, device, replies);
            return protocol.ToDevice(device, path, replies);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Debug.WriteLine($"[{Info.Id}] {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Sends one query and waits for its reply (normalized); null when none comes in time.</summary>
    private async Task<byte[]?> QueryAsync(IHidConnection connection, HidQuery query, CancellationToken token)
    {
        using var timeout = new CancellationTokenSource(_replyTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try
        {
            await connection.WriteAsync(query.Request, linked.Token).ConfigureAwait(false);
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

    /// <summary>The table entry for a path found with one collection's filter; null for an unknown product.</summary>
    private static DeviceDescriptor? Describe(IReadOnlyList<DeviceDescriptor> devices, string path) =>
        HidPath.ProductId(path) is ushort pid ? devices.FirstOrDefault(d => d.ProductId == pid) : null;
}
