using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Autostart;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// The services that depend on how the app was deployed. Packaged (MSIX or the dev registration):
/// ApplicationData.LocalSettings and the MSIX startup task. Unpackaged (portable ZIP): a JSON file in
/// %LOCALAPPDATA%\WirelessBatteryMonitor and the HKCU Run key.
/// </summary>
internal static class PackagingRegistration
{
    public static IServiceCollection AddAppIdentityServices(this IServiceCollection services) =>
        AppIdentity.IsPackaged
            ? services
                .AddSingleton<ISettingsStore, LocalSettingsStore>()
                .AddSingleton<IAutostartService, StartupTaskAutostart>()
            : services
                .AddSingleton<ISettingsStore, JsonFileSettingsStore>()
                .AddSingleton<IAutostartService, RegistryAutostart>();
}
