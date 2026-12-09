using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Corsair;

/// <summary>Reads every Corsair product in <see cref="CorsairDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class CorsairBatteryReader() : HidProtocolReader(
    new ProviderInfo("corsair", "Corsair", ProviderCapabilities.ChargingState),
    CorsairDevices.Table, CorsairDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
