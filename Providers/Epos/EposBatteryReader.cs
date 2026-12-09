using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Epos;

/// <summary>Reads every EPOS product in <see cref="EposDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class EposBatteryReader() : HidProtocolReader(
    new ProviderInfo("epos", "EPOS", ProviderCapabilities.None),
    EposDevices.Table, EposDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
