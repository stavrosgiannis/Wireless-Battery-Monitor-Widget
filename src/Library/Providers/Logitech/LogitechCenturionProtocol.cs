using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Logitech headsets that speak "Centurion" on their dongle's vendor collection (FFA0) instead of HID++: the
/// G PRO X 2 and G PRO X 3 LIGHTSPEED. Ported from HeadsetControl (lib/devices/protocols/logitech_centurion_protocol.hpp,
/// lib/devices/logitech_gpro_x2_lightspeed.hpp and logitech_gpro_x3_lightspeed.hpp, GPL-3). Read-only lookups and one battery get, as in
/// HeadsetControl's getBattery:
/// <list type="number">
/// <item>Ask the dongle (Root.getFeature, feature 0x0003) where its bridge to the headset is.</item>
/// <item>Ask the headset through the bridge (Root.getFeature, feature 0x0104) where its battery feature is.</item>
/// <item>Get the battery through the bridge: level in percent, state 1 or 2 is charging. When the headset has no
/// such feature, HeadsetControl's fixed older request (bridge 3, feature 4) is sent instead (PRO X 2 only; the
/// PRO X 3 has none, so it is not read).</item>
/// </list>
/// Frames are 64 bytes: a prefix (51, the report id, on the PRO X 2; 50 23 on the PRO X 3), length, flags, then the payload &lt;index&gt; &lt;function | software id&gt; ….
/// A bridge frame carries &lt;bridge&gt; 11 &lt;size&gt; and the headset's message 00 &lt;index&gt; &lt;function | sw&gt; …;
/// the dongle first acknowledges it (… 11), then forwards the headset's answer (… 10). The offsets below are
/// those of a whole report with the one-byte prefix (the bridge answer's data starts at byte 10); a longer
/// prefix shifts them all (<see cref="At"/>).
/// </summary>
internal sealed class LogitechCenturionProtocol : IHidBatteryProtocol
{
    private const byte SoftwareId = 0x01;
    private const byte BridgeSend = 0x10 | SoftwareId;   // bridge function 1 (send), our software id
    private const byte BridgeMessage = 0x10;             // bridge function 1 (message), from the dongle
    private const ushort BridgeFeature = 0x0003;
    private const ushort BatteryFeature = 0x0104;
    private const byte LegacyBridge = 0x03;
    private const byte LegacyBatteryIndex = 0x04;
    private const byte LegacySoftwareId = 0x0A;
    private const int MinLength = 13;

    /// <summary>The PRO X 2's report id, the one-byte prefix the offsets in this class are written for.</summary>
    public static readonly byte[] ProX2Prefix = [0x51];

    /// <summary>The PRO X 3's prefix (HeadsetControl logitech_gpro_x3_lightspeed.hpp FRAME_PREFIX; the G522's too).</summary>
    public static readonly byte[] ProX3Prefix = [0x50, 0x23];

    private readonly byte[] _prefix;
    private readonly int _shift;
    private readonly bool _legacyFallback;

    /// <param name="prefix">The bytes every frame starts with, before the length.</param>
    /// <param name="legacyFallback">Send HeadsetControl's fixed older battery request when the headset names no
    /// battery feature (the PRO X 2 does this; the PRO X 3 has no such request).</param>
    public LogitechCenturionProtocol(string id, byte[] prefix, bool legacyFallback)
    {
        Id = id;
        _prefix = prefix;
        _shift = prefix.Length - 1;
        _legacyFallback = legacyFallback;
    }

    public string Id { get; }

    /// <summary>Byte <paramref name="i"/> of a frame, counted as if its prefix were one byte long.</summary>
    private byte At(byte[] r, int i) => r[i + _shift];

    private bool HasPrefix(byte[] r) => r.Length >= MinLength + _shift && r.AsSpan(0, _prefix.Length).SequenceEqual(_prefix);

    /// <summary>Dongle: Root (index 0) getFeature(0x0003), with the exact payload length.</summary>
    internal byte[] BridgeLookup => [.. _prefix, 0x05, 0x00, 0x00, SoftwareId, BridgeFeature >> 8, BridgeFeature & 0xFF];

    /// <summary>HeadsetControl's older fixed battery request (bridge 3, battery feature 4, G HUB's software id).</summary>
    internal byte[] LegacyBatteryRequest => [.. _prefix, 0x08, 0x00, LegacyBridge, 0x10 | LegacySoftwareId, 0x00, 0x03, 0x00, LegacyBatteryIndex, LegacySoftwareId];

    /// <summary>Headset behind bridge <paramref name="bridge"/>: Root (index 0) getFeature(0x0104).</summary>
    internal byte[] BatteryLookup(byte bridge) => BridgeFrame(bridge, [0x00, 0x00, SoftwareId, BatteryFeature >> 8, BatteryFeature & 0xFF]);

    /// <summary>Headset behind bridge <paramref name="bridge"/>: battery feature at <paramref name="index"/>, function 0 (get).</summary>
    internal byte[] BatteryGet(byte bridge, byte index) => BridgeFrame(bridge, [0x00, index, SoftwareId]);

    private byte[] BridgeFrame(byte bridge, byte[] message) =>
        [.. _prefix, (byte)(4 + message.Length + 1), 0x00, bridge, BridgeSend, 0x00, (byte)message.Length, .. message];

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
    [
        new(BridgeLookup, IsBridgeLookupReply, r => IsError(r) || At(r, 5) == 0),
        new(BatteryLookup(0), r => IsBridgeReplyFrom(r, 0x00, SoftwareId, null), StopsAfterLookup)
        {
            Resolve = replies =>
            {
                byte bridge = At(replies[0], 5);
                return new(BatteryLookup(bridge), r => IsBridgeReplyFrom(r, 0x00, SoftwareId, bridge), StopsAfterLookup);
            },
        },
        new(BatteryGet(0, 0), IsAnyBatteryReply, StopsReading)
        {
            Resolve = replies =>
            {
                byte bridge = At(replies[0], 5), index = At(replies[1], 10);
                return index == 0
                    ? new(LegacyBatteryRequest, IsLegacyBatteryReply, StopsReading)
                    : new(BatteryGet(bridge, index), r => IsBridgeReplyFrom(r, index, SoftwareId, bridge), StopsReading);
            },
        },
    ];

    /// <summary>The dongle's answer to Root.getFeature (feature index 0, function 0, our software id) or its error.</summary>
    private bool IsBridgeLookupReply(byte[] r) =>
        HasPrefix(r)
        && ((At(r, 3) == 0x00 && At(r, 4) == SoftwareId) || (At(r, 3) == 0xFF && At(r, 4) == 0x00 && At(r, 5) == SoftwareId));

    /// <summary>
    /// The headset's answer forwarded by the bridge: from feature <paramref name="index"/> with the request's
    /// software id (or an error about it); or the dongle turning the request away, or saying the headset left.
    /// <paramref name="bridge"/> null accepts any bridge (the listener's template).
    /// </summary>
    private bool IsBridgeReplyFrom(byte[] r, byte index, byte softwareId, byte? bridge)
    {
        if (!HasPrefix(r)) return false;
        if (At(r, 3) == 0xFF) return (bridge is null || At(r, 4) == bridge) && (At(r, 5) & 0xF0) == BridgeSend - SoftwareId; // bridge rejected it
        if (bridge is not null && At(r, 3) != bridge) return false;
        if (IsDisconnectEvent(r)) return true;
        if (At(r, 4) != BridgeMessage || At(r, 7) != 0x00) return false;
        return (At(r, 8) == index && At(r, 9) == softwareId) || (At(r, 8) == 0xFF && At(r, 9) == index);
    }

    /// <summary>
    /// HeadsetControl's checks for the fixed request: an 11-byte frame from feature 4, or the 5-byte power event
    /// with the headset off.
    /// </summary>
    private bool IsLegacyBatteryReply(byte[] r) =>
        HasPrefix(r) && ((At(r, 1) == 0x0B && At(r, 8) == LegacyBatteryIndex) || IsPowerOffEvent(r));

    private bool IsPowerOffEvent(byte[] r) => At(r, 1) == 0x05 && IsDisconnectEvent(r);

    /// <summary>Template for the listener: any battery answer, to our query or (PRO X 2) to G HUB's fixed one.</summary>
    private bool IsAnyBatteryReply(byte[] r) =>
        (_legacyFallback ? IsLegacyBatteryReply(r) : HasPrefix(r) && IsPowerOffEvent(r))
        || (HasPrefix(r) && At(r, 4) == BridgeMessage && At(r, 7) == 0x00
            && At(r, 8) is not (0x00 or 0xFF) && At(r, 9) == SoftwareId);

    /// <summary>Error frames: FF &lt;index&gt; &lt;function | sw&gt; &lt;code&gt;.</summary>
    private bool IsError(byte[] r) => At(r, 3) == 0xFF;

    /// <summary>The bridge's event "headset connected / disconnected": function 0, software id 0, flag at byte 6.</summary>
    private bool IsDisconnectEvent(byte[] r) => At(r, 3) != 0xFF && At(r, 4) == 0x00 && At(r, 5) == 0x00 && At(r, 6) == 0x00;

    /// <summary>Rejected, errors or "headset gone": the headset is off or out of range, nothing more to ask.</summary>
    private bool StopsReading(byte[] r) => IsError(r) || IsDisconnectEvent(r) || At(r, 8) == 0xFF;

    /// <summary>After the battery lookup also when the headset names no battery feature and there is no fallback.</summary>
    private bool StopsAfterLookup(byte[] r) => StopsReading(r) || (!_legacyFallback && At(r, 10) == 0);

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (replies.Count < 3) return null;
        var r = replies[2];
        if (StopsReading(r)) return null;
        int level = At(r, 10);
        if (level > 100) return null;
        bool legacy = At(replies[1], 10) == 0; // the headset named no battery feature: the fixed request was sent
        bool charging = legacy ? At(r, 12) == 0x02 : At(r, 12) is 0x01 or 0x02;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(level, charging));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => 
        HidReport.Pick(reply, 3 + _shift, 4 + _shift, 8 + _shift, 9 + _shift, 10 + _shift, 12 + _shift);

    /// <summary>
    /// Every other Centurion frame (acknowledgements, answers to G HUB's other requests) except events: the dongle's
    /// own (bridge connected / disconnected) and those the headset sends through the bridge (software id 0).
    /// </summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report)
    {
        if (!HasPrefix(report)) return false;
        bool dongleEvent = At(report, 4) != BridgeMessage && (At(report, 4) & 0x0F) == 0 && At(report, 3) != 0xFF;
        bool headsetEvent = At(report, 4) == BridgeMessage && At(report, 7) == 0x00 && (At(report, 9) & 0x0F) == 0;
        return !dongleEvent && !headsetEvent;
    }
}
