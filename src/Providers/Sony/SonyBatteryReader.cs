using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Sony;

/// <summary>Reads every Sony product in <see cref="SonyDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class SonyBatteryReader() : HidProtocolReader(
    new ProviderInfo("sony", "Sony", ProviderCapabilities.ChargingState),
    SonyDevices.Table, SonyDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
