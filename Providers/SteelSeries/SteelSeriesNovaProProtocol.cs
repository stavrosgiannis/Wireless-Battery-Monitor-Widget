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

    public byte[] StatusRequest(DeviceDescriptor device) => [SteelSeriesStatus.RequestId, SteelSeriesStatus.Command];

    public bool IsStatusReply(DeviceDescriptor device, byte[] report) => SteelSeriesStatus.IsStatusReply(report);

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, byte[] reply) =>
        SteelSeriesStatus.IsOffline(reply) ? null : SteelSeriesStatus.ToDevice(path, device.Name, reply);

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => SteelSeriesStatus.Fingerprint(reply);

    /// <summary>Any other 06 xx answer (SteelSeries GG asks for more than the status).</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) =>
        report.Length > 1 && report[0] == SteelSeriesStatus.RequestId;
}
