using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>Reads the Logitech G headsets in <see cref="LogitechHeadsetDevices.Table"/> with the shared <see cref="HidProtocolReader"/>.</summary>
internal sealed class LogitechHeadsetReader() : HidProtocolReader(
    new ProviderInfo("logitech-headsets", "Logitech G headsets", ProviderCapabilities.ChargingState),
    LogitechHeadsetDevices.Table, LogitechHeadsetDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(60));
