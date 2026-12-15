using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// The Arctis Nova Pro base station: status request 06 B0, reply decoded by <see cref="SteelSeriesStatus"/>.
/// The station was not seen to push anything on its own (headset level, charging and slot changes only show
/// up when asked), hence the reader's short safety poll.
/// </summary>
internal sealed class SteelSeriesNovaProProtocol : IHidBatteryProtocol
{
    public const string ProtocolId = "steelseries-novapro";

    public string Id => ProtocolId;

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new([SteelSeriesStatus.RequestId, SteelSeriesStatus.Command], SteelSeriesStatus.IsStatusReply)];

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies) =>
        SteelSeriesStatus.IsOffline(replies[0]) ? null : SteelSeriesStatus.ToDevice(path, device.Name, replies[0]);

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => SteelSeriesStatus.Fingerprint(reply);

    /// <summary>Any other 06 xx answer (SteelSeries GG asks for more than the status).</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) =>
        report.Length > 1 && report[0] == SteelSeriesStatus.RequestId;
}
