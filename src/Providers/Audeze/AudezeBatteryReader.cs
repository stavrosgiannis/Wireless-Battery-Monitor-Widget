using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Audeze;

/// <summary>Reads every Audeze product in <see cref="AudezeDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class AudezeBatteryReader() : HidProtocolReader(
    new ProviderInfo("audeze", "Audeze", ProviderCapabilities.None),
    AudezeDevices.Table, AudezeDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
