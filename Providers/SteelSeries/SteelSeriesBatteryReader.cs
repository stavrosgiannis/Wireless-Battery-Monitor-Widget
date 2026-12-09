using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// Reads every SteelSeries product in <see cref="SteelSeriesDevices.Table"/> with the shared
/// <see cref="HidProtocolReader"/>.
/// </summary>
internal sealed class SteelSeriesBatteryReader() : HidProtocolReader(
    new ProviderInfo("steelseries", "SteelSeries", ProviderCapabilities.ChargingState | ProviderCapabilities.ExtraBatteries),
    SteelSeriesDevices.Table, SteelSeriesDevices.Protocols, WindowsHidTransport.Instance,
    safetyPollInterval: TimeSpan.FromSeconds(30)); // short: the Nova Pro base pushes no changes
