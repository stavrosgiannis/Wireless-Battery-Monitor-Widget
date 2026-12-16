using System.Collections.Concurrent;
using System.Text;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using static Wireless_Battery_Monitor_Widget.Providers.Logitech.LogitechBatteryDecoder;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Reads the devices behind one HID++ endpoint: a receiver (LIGHTSPEED / Unifying / Bolt) with numbered
/// slots, or a directly connected device. Remembers what it learned once per device (name, kind, battery
/// feature) and the last reading. Used by <see cref="LogitechBatteryReader"/>, which finds the endpoints.
/// <para>
/// Fast on purpose, because nothing of a receiver shows until its slots are done: a slot that doesn't answer
/// at all (empty, or the device is off) costs one request timeout instead of one per battery feature, and the
/// scan ends as soon as every device the receiver has paired has answered.
/// </para>
/// </summary>
internal sealed class HidppEndpointReader
{
    public const byte MaxReceiverSlots = 6;
    public const ushort FeatureRoot = 0x0000;
    public const ushort FeatureNameAndType = 0x0005;
    public const byte ErrorUnknownDevice = 0x08;
    public const string FallbackName = "Logitech-Gerät";

    /// <summary>HID++ 1.0 receiver registers.</summary>
    public const byte RegisterNotifications = 0x00;
    public const byte RegisterConnectionState = 0x02;
    private const byte WirelessNotificationsFlag = 0x01; // bit 8 of the 24-bit register, i.e. bit 0 of byte 1

    /// <summary>Per device: what we learned once (name, kind, feature index) and the last reading.</summary>
    private readonly ConcurrentDictionary<string, KnownDevice> _known = new();

    public static string DeviceKey(string longPath, byte index) => $"{longPath}#{index}";

    public bool TryGetKnown(string key, out KnownDevice known) => _known.TryGetValue(key, out known!);

    /// <summary>Forgets the devices of endpoints that are gone.</summary>
    public void ForgetAllBut(IReadOnlyCollection<string> longPaths)
    {
        foreach (string key in _known.Keys.Where(k => !longPaths.Any(p => k.StartsWith(p, StringComparison.Ordinal))).ToList())
            _known.TryRemove(key, out _);
    }

    /// <summary>
    /// Reads every device behind <paramref name="channel"/>; <paramref name="found"/> gets each one as soon as
    /// it is read. <paramref name="enableNotifications"/>: turn on the receiver's link notifications.
    /// </summary>
    public async Task<List<WirelessDevice>> ReadAsync(IHidppChannel channel, bool enableNotifications,
        Action<WirelessDevice> found, CancellationToken token)
    {
        var result = new List<WirelessDevice>();
        var (receiverLink, directLink) = ConnectionOf(channel.Path);
        if (await IsDirectDeviceAsync(channel, token).ConfigureAwait(false))
        {
            var (device, _) = await ReadDeviceAsync(channel, Hidpp.DirectDeviceIndex, directLink, token).ConfigureAwait(false);
            if (device is not null)
            {
                result.Add(device);
                found(device);
            }
            return result;
        }

        if (enableNotifications) await EnableReceiverNotificationsAsync(channel, token).ConfigureAwait(false);
        int? paired = IsBolt(channel.Path) ? null : await PairedCountAsync(channel, token).ConfigureAwait(false);
        int answered = 0;
        for (byte index = 1; index <= MaxReceiverSlots; index++)
        {
            // Every paired device has answered: the other slots are empty. Only a device we already know
            // (shown with its last value while asleep) is still asked for.
            if (answered >= paired && !KnowsSlotFrom(channel.Path, index)) break;

            var (device, slot) = await ReadDeviceAsync(channel, index, receiverLink, token).ConfigureAwait(false);
            if (slot == SlotState.Answered) answered++;
            if (device is null) continue;
            result.Add(device);
            found(device);
        }
        return result;
    }

    /// <summary>A directly connected device answers the ping at 0xFF (protocol 2.0 or later); a receiver doesn't.</summary>
    private static async Task<bool> IsDirectDeviceAsync(IHidppChannel channel, CancellationToken token)
    {
        var ping = await channel.RequestAsync(Hidpp.DirectDeviceIndex, 0, 1, token).ConfigureAwait(false);
        return ping is { IsError: false } reply && reply.Parameters.Length > 0 && reply.Parameters[0] >= 2;
    }

    /// <summary>
    /// Number of paired devices from the receiver's connection state register (byte 1, as Solaar reads it);
    /// null when the receiver can't tell or says none, then every slot is asked. Bolt receivers don't have
    /// the register in that form.
    /// </summary>
    private static async Task<int?> PairedCountAsync(IHidppChannel channel, CancellationToken token)
    {
        var state = await channel.RegisterAsync(Hidpp.GetRegister, RegisterConnectionState, token).ConfigureAwait(false);
        return state is { Length: >= 2 } && state[1] > 0 ? state[1] : null;
    }

    private static bool IsBolt(string path) => LogitechDevices.ReceiverFamily(HidPath.ProductId(path)) == "Bolt";

    private bool KnowsSlotFrom(string longPath, byte index)
    {
        for (byte i = index; i <= MaxReceiverSlots; i++)
            if (_known.ContainsKey(DeviceKey(longPath, i))) return true;
        return false;
    }

    /// <summary>
    /// Receivers only report link changes when "wireless notifications" are on (register 0x00). The flag
    /// is volatile (cleared when the receiver is replugged or the PC sleeps), so it is checked on every read;
    /// only that bit is set, all others are kept. Logitech's own software sets it too.
    /// </summary>
    private static async Task EnableReceiverNotificationsAsync(IHidppChannel channel, CancellationToken token)
    {
        var flags = await channel.RegisterAsync(Hidpp.GetRegister, RegisterNotifications, token).ConfigureAwait(false);
        if (flags is null || (flags[1] & WirelessNotificationsFlag) != 0) return;

        var set = await channel.RegisterAsync(Hidpp.SetRegister, RegisterNotifications, token,
            flags[0], (byte)(flags[1] | WirelessNotificationsFlag), flags[2]).ConfigureAwait(false);
        AppLog.Info("Logitech", $"Wireless notifications {(set is null ? "could not be enabled" : "enabled")} on {channel.Path}");
    }

    /// <summary>How a slot reacted: a device answered, the receiver answered for it (error), or nothing came back.</summary>
    public enum SlotState { Answered, Error, Silent }

    private async Task<(WirelessDevice? Device, SlotState Slot)> ReadDeviceAsync(IHidppChannel channel, byte index, Link link,
        CancellationToken token)
    {
        string key = DeviceKey(channel.Path, index);
        _known.TryGetValue(key, out var known);

        if (known is null)
        {
            var (featureIndex, featureId, slot) = await FindBatteryFeatureAsync(channel, index, token).ConfigureAwait(false);
            if (featureIndex is null) return (null, slot); // empty slot, switched off, or no battery
            var (name, kind) = await ReadNameAndKindAsync(channel, index, token).ConfigureAwait(false);
            known = new KnownDevice(key, name, kind, featureIndex.Value, featureId);
            _known[key] = known;
        }

        var reply = await channel.RequestAsync(index, known.FeatureIndex, StatusFunction(known.FeatureId), token)
            .ConfigureAwait(false);
        if (reply is { IsError: true, ErrorCode: ErrorUnknownDevice })
        {
            _known.TryRemove(key, out _); // unpaired
            return (null, SlotState.Error);
        }

        if (reply is { IsError: false } ok)
        {
            known.LinkDown = false;
            if (Decode(known.FeatureId, ok.Parameters, known.LastReading) is { } reading) known.LastReading = reading;
        }
        // Otherwise the device is asleep or out of range: keep showing the last known value, unless the
        // receiver said that its link is down (switched off, or asleep deeply enough to drop the link).

        var state = reply is null ? SlotState.Silent : reply.Value.IsError ? SlotState.Error : SlotState.Answered;
        if (known.LinkDown && state != SlotState.Answered) return (null, state);
        if (known.LastReading is not { } last) return (null, state);
        return (new WirelessDevice(key, known.Name, known.Kind, link.Connection, last, link.ReceiverName), state);
    }

    /// <summary>
    /// Asks for the battery features in order. Stops at the first one the device has, and as soon as a request
    /// gets no answer at all or the receiver says the slot is empty: the other features wouldn't fare better.
    /// </summary>
    private static async Task<(byte? Index, ushort FeatureId, SlotState Slot)> FindBatteryFeatureAsync(
        IHidppChannel channel, byte device, CancellationToken token)
    {
        var slot = SlotState.Error;
        foreach (ushort feature in BatteryFeatures)
        {
            var reply = await GetFeatureAsync(channel, device, feature, token).ConfigureAwait(false);
            if (reply is null) return (null, 0, SlotState.Silent);
            if (reply.Value.IsError)
            {
                // The device itself rejecting the request still means it is there.
                if (reply.Value.ErrorCode == ErrorUnknownDevice || slot == SlotState.Error) return (null, 0, SlotState.Error);
                continue;
            }
            slot = SlotState.Answered;
            if (FeatureIndexOf(reply.Value) is byte index) return (index, feature, slot);
        }
        return (null, 0, slot);
    }

    /// <summary>Root.getFeature: maps a feature id to its index on this device. Null: no answer in time.</summary>
    private static Task<HidppReply?> GetFeatureAsync(IHidppChannel channel, byte device, ushort feature, CancellationToken token) =>
        channel.RequestAsync(device, (byte)FeatureRoot, 0, token, (byte)(feature >> 8), (byte)feature);

    /// <summary>The feature index of a getFeature reply; null when the device doesn't have the feature.</summary>
    private static byte? FeatureIndexOf(HidppReply reply) =>
        !reply.IsError && reply.Parameters.Length > 0 && reply.Parameters[0] != 0 ? reply.Parameters[0] : null;

    private static async Task<(string Name, DeviceKind Kind)> ReadNameAndKindAsync(IHidppChannel channel, byte device, CancellationToken token)
    {
        var feature = await GetFeatureAsync(channel, device, FeatureNameAndType, token).ConfigureAwait(false);
        if (feature is not { } f || FeatureIndexOf(f) is not byte index) return (FallbackName, DeviceKind.Unknown);

        var count = await channel.RequestAsync(device, index, 0, token).ConfigureAwait(false);
        int length = count is { IsError: false } c && c.Parameters.Length > 0 ? c.Parameters[0] : 0;
        var name = new StringBuilder();
        while (name.Length < length)
        {
            var chunk = await channel.RequestAsync(device, index, 1, token, (byte)name.Length).ConfigureAwait(false);
            if (chunk is not { IsError: false } part) break;
            int take = Math.Min(length - name.Length, part.Parameters.Length);
            name.Append(Encoding.UTF8.GetString(part.Parameters, 0, take).TrimEnd('\0'));
            if (take == 0) break;
        }

        var type = await channel.RequestAsync(device, index, 2, token).ConfigureAwait(false);
        var kind = type is { IsError: false } t && t.Parameters.Length > 0 ? KindFromDeviceType(t.Parameters[0]) : DeviceKind.Unknown;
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

    private readonly record struct Link(ConnectionType Connection, string? ReceiverName);

    /// <summary>The receiver reported that the device in <paramref name="index"/> lost its link: hide it until it answers again.</summary>
    public void MarkLinkDown(string longPath, byte index)
    {
        if (_known.TryGetValue(DeviceKey(longPath, index), out var known)) known.LinkDown = true;
    }

    /// <summary>Read and written by reads and by battery events on another thread; a reference swap is atomic.</summary>
    internal sealed record KnownDevice(string Key, string Name, DeviceKind Kind, byte FeatureIndex, ushort FeatureId)
    {
        private volatile BatteryState? _lastReading;
        private volatile bool _linkDown;

        /// <summary>Set by a link-down notification, cleared by the next answer: the device isn't listed meanwhile.</summary>
        public bool LinkDown
        {
            get => _linkDown;
            set => _linkDown = value;
        }

        public BatteryState? LastReading
        {
            get => _lastReading;
            set => _lastReading = value;
        }
    }
}
