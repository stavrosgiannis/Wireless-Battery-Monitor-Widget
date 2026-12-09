using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Jabra;

/// <summary>Reads every Jabra product in <see cref="JabraDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class JabraBatteryReader() : HidProtocolReader(
    new ProviderInfo("jabra", "Jabra", ProviderCapabilities.ChargingState),
    JabraDevices.Table, JabraDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
