using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.HyperX;

/// <summary>Reads every HyperX product in <see cref="HyperXDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class HyperXBatteryReader() : HidProtocolReader(
    new ProviderInfo("hyperx", "HyperX", ProviderCapabilities.ChargingState),
    HyperXDevices.Table, HyperXDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
