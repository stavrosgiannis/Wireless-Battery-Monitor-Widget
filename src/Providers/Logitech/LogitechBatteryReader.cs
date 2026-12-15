using System.Diagnostics;
using System.Text.RegularExpressions;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Reads battery levels of Logitech devices over HID++ 2.0: devices behind LIGHTSPEED / Unifying / Bolt
/// receivers as well as directly connected ones. Supports the Unified Battery (0x1004), Battery Status
/// (0x1000) and Battery Voltage (0x1001) features. Changes arrive as events (LogitechBatteryReader.Events.cs);
/// the provider's poll is only a safety net. Every HID access (find, open, watch, listen) goes through an
/// <see cref="IHidTransport"/>, so tests drive the whole reader with a fake one.
/// </summary>
internal sealed partial class LogitechBatteryReader : IWatchingBatteryReader
{
    private readonly IHidTransport _transport;

    /// <param name="transport">Finds, opens and watches the HID++ collections (the app's parameterless
    /// constructor in LogitechBatteryReader.Windows.cs passes <c>WindowsHidTransport.Instance</c>).</param>
    public LogitechBatteryReader(IHidTransport transport) => _transport = transport;

    /// <summary>Per endpoint and slot: what we learned once and the last reading.</summary>
    private readonly HidppEndpointReader _endpoints = new();

    /// <summary>Receiver-slot ids hidden behind their cable entry; replaced (never mutated) by each read.</summary>
    private volatile HashSet<string> _hiddenDuplicates = [];

    public ProviderInfo Info { get; } = new("logitech", "Logitech HID++",
        ProviderCapabilities.ChargingState | ProviderCapabilities.ConnectionEvents);

    public Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token) => ReadAllAsync(_ => { }, token);

    /// <summary>
    /// Reads all endpoints (receivers, cable and Bluetooth devices) at once, each over its own handles, so a
    /// receiver with silent slots doesn't hold back a device on another endpoint.
    /// </summary>
    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(Action<WirelessDevice> found, CancellationToken token)
    {
        var finds = await Task.WhenAll(
            _transport.FindAsync(LogitechDevices.LongReports),
            _transport.FindAsync(LogitechDevices.ShortReports),
            _transport.FindAsync(LogitechDevices.BleReports)).ConfigureAwait(false);
        var (longPaths, shortPaths) = (finds[0], finds[1]);
        var blePaths = finds[2].Where(LogitechDevices.IsBluetooth);
        longPaths = [.. longPaths.Concat(blePaths).Distinct(StringComparer.OrdinalIgnoreCase)];
        var endpoints = longPaths.ToDictionary(p => p, p => shortPaths.FirstOrDefault(s => IsSameInterface(s, p)),
            StringComparer.OrdinalIgnoreCase);

        var reads = await Task.WhenAll(endpoints.Select(e => ReadEndpointAsync(e.Key, e.Value, found, token)))
            .ConfigureAwait(false);

        // Forget devices whose receiver is gone.
        _endpoints.ForgetAllBut(longPaths);

        SyncListeners(endpoints);
        return WithoutCableDuplicates([.. reads.SelectMany(r => r)]);
    }

    private async Task<List<WirelessDevice>> ReadEndpointAsync(string longPath, string? shortPath,
        Action<WirelessDevice> found, CancellationToken token)
    {
        await Task.Yield(); // opening blocks for a moment; the other endpoints shouldn't wait for that
        try
        {
            using var channel = HidppChannel.TryOpen(_transport, longPath, shortPath);
            if (channel is null) return [];
            return await _endpoints.ReadAsync(channel, enableNotifications: _listeners is not null, found, token)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Logitech", $"{longPath}: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// A LIGHTSPEED device plugged in by cable shows up twice: as the cable device and, with its last known
    /// value, in its receiver slot. Keep the cable entry, which has the live charging state. Matched by name,
    /// so two identical devices (one wired, one wireless) would show as one.
    /// </summary>
    private List<WirelessDevice> WithoutCableDuplicates(List<WirelessDevice> devices)
    {
        var wired = devices.Where(d => d.Connection == ConnectionType.UsbCable).Select(d => d.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool IsDuplicate(WirelessDevice d) => d.Connection == ConnectionType.UsbReceiver && wired.Contains(d.Name);
        _hiddenDuplicates = devices.Where(IsDuplicate).Select(d => d.Id).ToHashSet();
        return devices.Where(d => !IsDuplicate(d)).ToList();
    }

    /// <summary>
    /// True when two collection paths belong to the same USB interface, e.g.
    /// ...MI_02&amp;Col01#9&amp;2c17d50&amp;0&amp;0000#... and ...MI_02&amp;Col02#9&amp;2c17d50&amp;0&amp;0001#...
    /// </summary>
    internal static bool IsSameInterface(string a, string b) =>
        string.Equals(InterfaceKey(a), InterfaceKey(b), StringComparison.OrdinalIgnoreCase);

    private static string InterfaceKey(string path) => CollectionPattern().Replace(path, "#$1#");

    [GeneratedRegex(@"&Col[0-9A-F]+#([^#]*)&[0-9A-F]{4}#", RegexOptions.IgnoreCase)]
    private static partial Regex CollectionPattern();
}
