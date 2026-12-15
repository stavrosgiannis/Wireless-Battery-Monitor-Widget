using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Where a one-query status reply keeps its values. Offsets count from the first byte of the normalized
/// reply (see <see cref="HidReport.Normalize"/>), as in HeadsetControl.
/// </summary>
/// <param name="Request">The status request (report id first).</param>
/// <param name="ReplyPrefix">The bytes every status reply starts with.</param>
/// <param name="MinLength">Shortest valid reply.</param>
/// <param name="LevelOffset">The battery level byte.</param>
/// <param name="LevelMin">Raw level meaning 0 %.</param>
/// <param name="LevelMax">Raw level meaning 100 % (100 when the byte is a percentage already).</param>
/// <param name="OfflineOffset">Byte that says the headset is off or out of range; -1: none.</param>
/// <param name="OfflineValues">Values of that byte meaning offline.</param>
/// <param name="ChargingOffset">Byte that holds the charging state; -1: the device can't tell (charging unknown).</param>
/// <param name="ChargingValues">Values of that byte meaning charging; any other value means not charging.</param>
internal sealed record StatusLayout(
    byte[] Request,
    byte[] ReplyPrefix,
    int MinLength,
    int LevelOffset,
    int LevelMin,
    int LevelMax,
    int OfflineOffset = -1,
    byte[]? OfflineValues = null,
    int ChargingOffset = -1,
    byte[]? ChargingValues = null);

/// <summary>
/// A protocol with one status query whose reply holds level, charging and online state at fixed offsets
/// (most SteelSeries headsets and many others). Each layout is its own protocol with its own id.
/// </summary>
internal sealed class StatusQueryProtocol(string id, StatusLayout layout) : IHidBatteryProtocol
{
    public string Id { get; } = id;

    public StatusLayout Layout { get; } = layout;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) => [new(Layout.Request, IsReply)];

    private bool IsReply(byte[] report) => HidReport.StartsWith(report, Layout.ReplyPrefix, Layout.MinLength);

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var reply = replies[0];
        if (Layout.OfflineOffset >= 0 && (Layout.OfflineValues ?? []).Contains(reply[Layout.OfflineOffset])) return null;
        bool? charging = Layout.ChargingOffset >= 0 ? (Layout.ChargingValues ?? []).Contains(reply[Layout.ChargingOffset]) : null;
        int percent = HidReport.Percent(reply[Layout.LevelOffset], Layout.LevelMin, Layout.LevelMax);
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(percent, charging));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) =>
        HidReport.Pick(reply, Layout.LevelOffset, Layout.OfflineOffset, Layout.ChargingOffset);

    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => false;
}
