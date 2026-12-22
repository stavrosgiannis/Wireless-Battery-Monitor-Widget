using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Providers.BatteryHub;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// Composition root for the battery side of the app. Every device comes from one reader, the helper program with
/// BatteryHub's drivers; the monitor and the UI would take any number of <see cref="IBatteryProvider"/>s from the
/// container.
/// </summary>
internal static class ProviderRegistration
{
    public static IServiceCollection AddBatteryProviders(this IServiceCollection services) => services
        .AddSingleton<DeviceReaderHost>()
        .AddSingleton<IBatteryProvider>(sp => new ReaderBatteryProvider(new BatteryHubReader(
            sp.GetRequiredService<DeviceReaderHost>(), new WindowsDeviceChanges(), TimeProvider.System)))
        .AddSingleton<BatteryMonitor>();
}
