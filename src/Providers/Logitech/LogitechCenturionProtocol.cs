using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Logitech headsets that speak "Centurion" on their dongle's vendor collection (FFA0) instead of HID++: the
/// G PRO X 2 LIGHTSPEED. Ported from HeadsetControl (lib/devices/protocols/logitech_centurion_protocol.hpp and
/// lib/devices/logitech_gpro_x2_lightspeed.hpp, GPL-3). Read-only lookups and one battery get, as in
/// HeadsetControl's getBattery:
/// <list type="number">
/// <item>Ask the dongle (Root.getFeature, feature 0x0003) where its bridge to the headset is.</item>
/// <item>Ask the headset through the bridge (Root.getFeature, feature 0x0104) where its battery feature is.</item>
/// <item>Get the battery through the bridge: level in percent, state 1 or 2 is charging. When the headset has no
/// such feature, HeadsetControl's fixed older request (bridge 3, feature 4) is sent instead.</item>
/// </list>
/// Frames are 64 bytes: 51 (report id), length, flags, then the payload &lt;index&gt; &lt;function | software id&gt; ….
/// A bridge frame carries &lt;bridge&gt; 11 &lt;size&gt; and the headset's message 00 &lt;index&gt; &lt;function | sw&gt; …;
/// the dongle first acknowledges it (… 11), then forwards the headset's answer (… 10). The offsets below are
/// those of the whole report: the bridge answer's data starts at byte 10.
/// </summary>
internal sealed class LogitechCenturionProtocol(string id) : IHidBatteryProtocol
{
    private const byte ReportId = 0x51;
    private const byte SoftwareId = 0x01;
    private const byte BridgeSend = 0x10 | SoftwareId;   // bridge function 1 (send), our software id
    private const byte BridgeMessage = 0x10;             // bridge function 1 (message), from the dongle
    private const ushort BridgeFeature = 0x0003;
    private const ushort BatteryFeature = 0x0104;
    private const byte LegacyBridge = 0x03;
    private const byte LegacyBatteryIndex = 0x04;
    private const byte LegacySoftwareId = 0x0A;
    private const int MinLength = 13;

    public string Id { get; } = id;

    /// <summary>Dongle: Root (index 0) getFeature(0x0003), with the exact payload length.</summary>
    internal static readonly byte[] BridgeLookup = [ReportId, 0x05, 0x00, 0x00, SoftwareId, BridgeFeature >> 8, BridgeFeature & 0xFF];

    /// <summary>HeadsetControl's older fixed battery request (bridge 3, battery feature 4, G HUB's software id).</summary>
    internal static readonly byte[] LegacyBatteryRequest = [ReportId, 0x08, 0x00, LegacyBridge, 0x10 | LegacySoftwareId, 0x00, 0x03, 0x00, LegacyBatteryIndex, LegacySoftwareId];

    /// <summary>Headset behind bridge <paramref name="bridge"/>: Root (index 0) getFeature(0x0104).</summary>
    internal static byte[] BatteryLookup(byte bridge) => BridgeFrame(bridge, [0x00, 0x00, SoftwareId, BatteryFeature >> 8, BatteryFeature & 0xFF]);

    /// <summary>Headset behind bridge <paramref name="bridge"/>: battery feature at <paramref name="index"/>, function 0 (get).</summary>
    internal static byte[] BatteryGet(byte bridge, byte index) => BridgeFrame(bridge, [0x00, index, SoftwareId]);

    private static byte[] BridgeFrame(byte bridge, byte[] message) =>
        [ReportId, (byte)(4 + message.Length + 1), 0x00, bridge, BridgeSend, 0x00, (byte)message.Length, .. message];

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
    [
        new(BridgeLookup, IsBridgeLookupReply, r => IsError(r) || r[5] == 0),
        new(BatteryLookup(0), r => IsBridgeReplyFrom(r, 0x00, SoftwareId, null), StopsReading)
        {
            Resolve = replies => new(BatteryLookup(replies[0][5]), r => IsBridgeReplyFrom(r, 0x00, SoftwareId, replies[0][5]), StopsReading),
        },
        new(BatteryGet(0, 0), IsAnyBatteryReply, StopsReading)
        {
            Resolve = replies =>
            {
                byte bridge = replies[0][5], index = replies[1][10];
                return index == 0
                    ? new(LegacyBatteryRequest, IsLegacyBatteryReply, StopsReading)
                    : new(BatteryGet(bridge, index), r => IsBridgeReplyFrom(r, index, SoftwareId, bridge), StopsReading);
            },
        },
    ];

    /// <summary>The dongle's answer to Root.getFeature (feature index 0, function 0, our software id) or its error.</summary>
    private static bool IsBridgeLookupReply(byte[] r) =>
        r.Length >= MinLength && r[0] == ReportId
        && ((r[3] == 0x00 && r[4] == SoftwareId) || (r[3] == 0xFF && r[4] == 0x00 && r[5] == SoftwareId));

    /// <summary>
    /// The headset's answer forwarded by the bridge: from feature <paramref name="index"/> with the request's
    /// software id (or an error about it); or the dongle turning the request away, or saying the headset left.
    /// <paramref name="bridge"/> null accepts any bridge (the listener's template).
    /// </summary>
    private static bool IsBridgeReplyFrom(byte[] r, byte index, byte softwareId, byte? bridge)
    {
        if (r.Length < MinLength || r[0] != ReportId) return false;
        if (r[3] == 0xFF) return (bridge is null || r[4] == bridge) && (r[5] & 0xF0) == BridgeSend - SoftwareId; // bridge rejected it
        if (bridge is not null && r[3] != bridge) return false;
        if (IsDisconnectEvent(r)) return true;
        if (r[4] != BridgeMessage || r[7] != 0x00) return false;
        return (r[8] == index && r[9] == softwareId) || (r[8] == 0xFF && r[9] == index);
    }

    /// <summary>
    /// HeadsetControl's checks for the fixed request: an 11-byte frame from feature 4, or the 5-byte power event
    /// with the headset off.
    /// </summary>
    private static bool IsLegacyBatteryReply(byte[] r) =>
        r.Length >= MinLength && r[0] == ReportId
        && ((r[1] == 0x0B && r[8] == LegacyBatteryIndex) || (r[1] == 0x05 && IsDisconnectEvent(r)));

    /// <summary>Template for the listener: any battery answer, to our query or to G HUB's fixed one.</summary>
    private static bool IsAnyBatteryReply(byte[] r) =>
        IsLegacyBatteryReply(r)
        || (r.Length >= MinLength && r[0] == ReportId && r[4] == BridgeMessage && r[7] == 0x00
            && r[8] is not (0x00 or 0xFF) && r[9] == SoftwareId);

    /// <summary>Error frames: FF &lt;index&gt; &lt;function | sw&gt; &lt;code&gt;.</summary>
    private static bool IsError(byte[] r) => r[3] == 0xFF;

    /// <summary>The bridge's event "headset connected / disconnected": function 0, software id 0, flag at byte 6.</summary>
    private static bool IsDisconnectEvent(byte[] r) => r[3] != 0xFF && r[4] == 0x00 && r[5] == 0x00 && r[6] == 0x00;

    /// <summary>Rejected, errors or "headset gone": the headset is off or out of range, nothing more to ask.</summary>
    private static bool StopsReading(byte[] r) => IsError(r) || IsDisconnectEvent(r) || r[8] == 0xFF;

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (replies.Count < 3) return null;
        var r = replies[2];
        if (StopsReading(r)) return null;
        int level = r[10];
        if (level > 100) return null;
        bool legacy = replies[1][10] == 0; // the headset named no battery feature: the fixed request was sent
        bool charging = legacy ? r[12] == 0x02 : r[12] is 0x01 or 0x02;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(level, charging));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => HidReport.Pick(reply, 3, 4, 8, 9, 10, 12);

    /// <summary>
    /// Every other Centurion frame (acknowledgements, answers to G HUB's other requests) except events: the dongle's
    /// own (bridge connected / disconnected) and those the headset sends through the bridge (software id 0).
    /// </summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report)
    {
        if (report.Length < MinLength || report[0] != ReportId) return false;
        bool dongleEvent = report[4] != BridgeMessage && (report[4] & 0x0F) == 0 && report[3] != 0xFF;
        bool headsetEvent = report[4] == BridgeMessage && report[7] == 0x00 && (report[9] & 0x0F) == 0;
        return !dongleEvent && !headsetEvent;
    }
}
