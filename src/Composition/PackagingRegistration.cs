using Microsoft.Extensions.DependencyInjection;
using Windows.Storage;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Autostart;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// The services that depend on how the app was deployed. Packaged (MSIX or the dev registration):
/// ApplicationData.LocalSettings and the MSIX startup task. Unpackaged (portable ZIP): a JSON file in
/// %LOCALAPPDATA%\WirelessBatteryMonitor and the HKCU Run key. Fetched device states go next to the settings in
/// both cases, never into the app's folder: the MSIX one is read-only.
/// </summary>
internal static class PackagingRegistration
{
    public static IServiceCollection AddAppIdentityServices(this IServiceCollection services) =>
        AppIdentity.IsPackaged
            ? services
                .AddSingleton<ISettingsStore, LocalSettingsStore>()
                .AddSingleton<IAutostartService, StartupTaskAutostart>()
                .AddDevicePrograms(ApplicationData.Current.LocalFolder.Path)
            : services
                .AddSingleton<ISettingsStore, JsonFileSettingsStore>()
                .AddSingleton<IAutostartService, RegistryAutostart>()
                .AddDevicePrograms(AppLog.Folder);

    private static IServiceCollection AddDevicePrograms(this IServiceCollection services, string dataFolder) =>
        services.AddSingleton(new DevicePrograms(
            bundledDir: Path.Combine(AppContext.BaseDirectory, "Devices"),
            downloadDir: Path.Combine(dataFolder, "devices")));
}
