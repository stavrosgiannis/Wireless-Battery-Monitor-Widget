using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Razer;

/// <summary>
/// Reads every Razer mouse in <see cref="RazerDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.
/// Razer mice push nothing the app can listen to, so the safety poll is the only regular read.
/// </summary>
internal sealed class RazerBatteryReader() : HidProtocolReader(
    new ProviderInfo("razer", "Razer", ProviderCapabilities.ChargingState),
    RazerDevices.Table, RazerDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
