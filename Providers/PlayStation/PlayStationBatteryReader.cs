using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.PlayStation;

/// <summary>
/// Reads every controller in <see cref="PlayStationDevices.Table"/> with the shared <see cref="HidProtocolReader"/>:
/// one streamed input report per reading, nothing is sent. Controllers report hundreds of times a second, so they
/// are polled instead of listened to; plugging in and out is still seen at once.
/// </summary>
internal sealed class PlayStationBatteryReader() : HidProtocolReader(
    new ProviderInfo("playstation", "PlayStation", ProviderCapabilities.ChargingState),
    PlayStationDevices.Table, PlayStationDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(30));
