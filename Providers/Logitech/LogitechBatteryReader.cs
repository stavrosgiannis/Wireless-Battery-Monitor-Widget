using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using static Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechBatteryDecoder;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Reads battery levels of Logitech devices over HID++ 2.0: devices behind LIGHTSPEED / Unifying / Bolt
/// receivers as well as directly connected ones. Supports the Unified Battery (0x1004), Battery Status
/// (0x1000) and Battery Voltage (0x1001) features. Changes arrive as events (LogitechBatteryReader.Events.cs);
/// the provider's poll is only a safety net.
/// </summary>
internal sealed partial class LogitechBatteryReader : IWatchingBatteryReader
{
    private const byte MaxReceiverSlots = 6;
    private const ushort FeatureRoot = 0x0000;
    private const ushort FeatureNameAndType = 0x0005;
    private const byte ErrorUnknownDevice = 0x08;
    private const string FallbackName = "Logitech-Gerät";

    /// <summary>Per device: what we learned once (name, kind, feature index) and the last reading.</summary>
    private readonly ConcurrentDictionary<string, KnownDevice> _known = new();

    /// <summary>Receiver-slot ids hidden behind their cable entry; replaced (never mutated) by each read.</summary>
    private volatile HashSet<string> _hiddenDuplicates = [];

    public ProviderInfo Info { get; } = new("logitech", "Logitech HID++",
        ProviderCapabilities.ChargingState | ProviderCapabilities.ConnectionEvents);

    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        var result = new List<WirelessDevice>();
        var longPaths = await HidDevice.FindAsync(LogitechDevices.LongReports).ConfigureAwait(false);
        var shortPaths = await HidDevice.FindAsync(LogitechDevices.ShortReports).ConfigureAwait(false);
        var blePaths = (await HidDevice.FindAsync(LogitechDevices.BleReports).ConfigureAwait(false)).Where(LogitechDevices.IsBluetooth);
        longPaths = [.. longPaths.Concat(blePaths).Distinct(StringComparer.OrdinalIgnoreCase)];
        var endpoints = longPaths.ToDictionary(p => p, p => shortPaths.FirstOrDefault(s => IsSameInterface(s, p)),
            StringComparer.OrdinalIgnoreCase);

        foreach (var (longPath, shortPath) in endpoints)
        {
            try
            {
                using var channel = HidppChannel.TryOpen(longPath, shortPath);
                if (channel is null) continue;

                var connection = ConnectionOf(longPath);
                var indexes = await GetDeviceIndexesAsync(channel, token).ConfigureAwait(false);
                if (indexes[0] != HidppChannel.DirectDeviceIndex)
                    await EnableReceiverNotificationsAsync(channel, token).ConfigureAwait(false);

                foreach (byte index in indexes)
                {
                    var link = index == HidppChannel.DirectDeviceIndex ? connection.Direct : connection.Receiver;
                    var device = await ReadDeviceAsync(channel, index, link, token).ConfigureAwait(false);
                    if (device is not null) result.Add(device);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[Logitech] {longPath}: {ex.Message}");
            }
        }

        // Forget devices whose receiver is gone.
        foreach (string key in _known.Keys.Where(k => !longPaths.Any(p => k.StartsWith(p, StringComparison.Ordinal))).ToList())
            _known.TryRemove(key, out _);

        SyncListeners(endpoints);
        return WithoutCableDuplicates(result);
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

    /// <summary>A directly connected device answers at 0xFF; a receiver has numbered slots.</summary>
    private static async Task<byte[]> GetDeviceIndexesAsync(HidppChannel channel, CancellationToken token)
    {
        var ping = await channel.RequestAsync(HidppChannel.DirectDeviceIndex, 0, 1, token).ConfigureAwait(false);
        bool isDirect = ping is { IsError: false } reply && reply.Parameters[0] >= 2;
        return isDirect
            ? [HidppChannel.DirectDeviceIndex]
            : Enumerable.Range(1, MaxReceiverSlots).Select(i => (byte)i).ToArray();
    }

    private async Task<WirelessDevice?> ReadDeviceAsync(HidppChannel channel, byte index, Link link, CancellationToken token)
    {
        string key = DeviceKey(channel.Path, index);
        _known.TryGetValue(key, out var known);

        if (known is null)
        {
            var (featureIndex, featureId) = await FindBatteryFeatureAsync(channel, index, token).ConfigureAwait(false);
            if (featureIndex is null) return null; // empty slot, switched off, or no battery
            var (name, kind) = await ReadNameAndKindAsync(channel, index, token).ConfigureAwait(false);
            known = new KnownDevice(key, name, kind, featureIndex.Value, featureId);
            _known[key] = known;
        }

        var reply = await channel.RequestAsync(index, known.FeatureIndex, StatusFunction(known.FeatureId), token)
            .ConfigureAwait(false);
        if (reply is { IsError: true, ErrorCode: ErrorUnknownDevice })
        {
            _known.TryRemove(key, out _); // unpaired
            return null;
        }

        if (reply is { IsError: false } ok && Decode(known.FeatureId, ok.Parameters) is { } reading)
            known.LastReading = reading;
        // Otherwise the device is asleep or out of range: keep showing the last known value.

        if (known.LastReading is not { } last) return null;
        return new WirelessDevice(key, known.Name, known.Kind, link.Connection, last, link.ReceiverName);
    }

    private static async Task<(byte? Index, ushort FeatureId)> FindBatteryFeatureAsync(
        HidppChannel channel, byte device, CancellationToken token)
    {
        foreach (ushort feature in BatteryFeatures)
        {
            byte? index = await GetFeatureIndexAsync(channel, device, feature, token).ConfigureAwait(false);
            if (index is not null) return (index, feature);
        }
        return (null, 0);
    }

    /// <summary>Root.getFeature: maps a feature id to its index on this device (null if unsupported or unreachable).</summary>
    private static async Task<byte?> GetFeatureIndexAsync(HidppChannel channel, byte device, ushort feature, CancellationToken token)
    {
        var reply = await channel.RequestAsync(device, (byte)FeatureRoot, 0, token, (byte)(feature >> 8), (byte)feature)
            .ConfigureAwait(false);
        return reply is { IsError: false } ok && ok.Parameters[0] != 0 ? ok.Parameters[0] : null;
    }

    private static async Task<(string Name, DeviceKind Kind)> ReadNameAndKindAsync(HidppChannel channel, byte device, CancellationToken token)
    {
        byte? index = await GetFeatureIndexAsync(channel, device, FeatureNameAndType, token).ConfigureAwait(false);
        if (index is null) return (FallbackName, DeviceKind.Unknown);

        var count = await channel.RequestAsync(device, index.Value, 0, token).ConfigureAwait(false);
        int length = count is { IsError: false } c ? c.Parameters[0] : 0;
        var name = new StringBuilder();
        while (name.Length < length)
        {
            var chunk = await channel.RequestAsync(device, index.Value, 1, token, (byte)name.Length).ConfigureAwait(false);
            if (chunk is not { IsError: false } part) break;
            int take = Math.Min(length - name.Length, part.Parameters.Length);
            name.Append(Encoding.UTF8.GetString(part.Parameters, 0, take).TrimEnd('\0'));
            if (take == 0) break;
        }

        var type = await channel.RequestAsync(device, index.Value, 2, token).ConfigureAwait(false);
        var kind = type is { IsError: false } t ? KindFromDeviceType(t.Parameters[0]) : DeviceKind.Unknown;
        return (name.Length > 0 ? name.ToString() : FallbackName, kind);
    }

    /// <summary>
    /// How devices behind this HID++ endpoint are connected. A receiver's slots are wireless; a device
    /// answering at index 0xFF is wired (USB cable) or, on a Bluetooth path, connected over BLE.
    /// </summary>
    private static (Link Receiver, Link Direct) ConnectionOf(string path)
    {
        bool isBluetooth = LogitechDevices.IsBluetooth(path);
        var direct = new Link(isBluetooth ? ConnectionType.BluetoothLe : ConnectionType.UsbCable, null);

        var receiver = new Link(ConnectionType.UsbReceiver, LogitechDevices.ReceiverFamily(HidPath.ProductId(path)));
        return (receiver, direct);
    }

    /// <summary>
    /// True when two collection paths belong to the same USB interface, e.g.
    /// ...MI_02&amp;Col01#9&amp;2c17d50&amp;0&amp;0000#... and ...MI_02&amp;Col02#9&amp;2c17d50&amp;0&amp;0001#...
    /// </summary>
    private static bool IsSameInterface(string a, string b) =>
        string.Equals(InterfaceKey(a), InterfaceKey(b), StringComparison.OrdinalIgnoreCase);

    private static string InterfaceKey(string path) => CollectionPattern().Replace(path, "#$1#");

    [GeneratedRegex(@"&Col[0-9A-F]+#([^#]*)&[0-9A-F]{4}#", RegexOptions.IgnoreCase)]
    private static partial Regex CollectionPattern();

    private static string DeviceKey(string longPath, byte index) => $"{longPath}#{index}";

    private readonly record struct Link(ConnectionType Connection, string? ReceiverName);

    /// <summary>Read and written by reads and by battery events on another thread; a reference swap is atomic.</summary>
    private sealed record KnownDevice(string Key, string Name, DeviceKind Kind, byte FeatureIndex, ushort FeatureId)
    {
        private volatile BatteryState? _lastReading;

        public BatteryState? LastReading
        {
            get => _lastReading;
            set => _lastReading = value;
        }
    }
}
