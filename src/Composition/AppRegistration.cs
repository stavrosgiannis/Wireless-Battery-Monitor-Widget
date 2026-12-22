using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Devices;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Notifications;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// Composition root for the app side: settings, notifications and alerts, the device report and the update
/// services. <c>App</c> only builds the container from this, <see cref="ProviderRegistration"/> and
/// <see cref="PackagingRegistration"/>, and wires the windows and the pill's menu to what it resolves. Singletons are
/// created when first resolved, which <c>App.OnLaunched</c> does in its start order.
/// </summary>
internal static class AppRegistration
{
    /// <param name="dispatcher">
    /// The UI thread's queue: <see cref="BatteryAlerts"/> and <see cref="UpdateCoordinator"/> move events from
    /// provider and notification threads onto it.
    /// </param>
    public static IServiceCollection AddAppServices(this IServiceCollection services, DispatcherQueue dispatcher) => services
        .AddSingleton(dispatcher)
        .AddSingleton<AppSettings>()
        .AddSingleton<NotificationService>()
        .AddSingleton<BatteryAlerts>()
        .AddSingleton<DeviceReportBuilder>()
        .AddUpdateServices();

    /// <summary>
    /// The update check (GitHub API client), the installer (download client, the app folder and the package kind
    /// this build updates with), <see cref="UpdateService"/> and the <see cref="UpdateCoordinator"/> around it, and
    /// the update of the devices alone (<see cref="DeviceUpdater"/>).
    /// </summary>
    private static IServiceCollection AddUpdateServices(this IServiceCollection services) => services
        .AddSingleton(_ => new UpdateChecker(ApiClient()))
        .AddSingleton(sp =>
        {
            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Wireless Battery Monitor Widget.exe");
            return new UpdateInstaller(
                sp.GetRequiredService<UpdateChecker>(),
                DownloadClient(),
                AppIdentity.IsPackaged ? UpdatePackageKind.Msix : UpdatePackageKind.Portable,
                Path.GetDirectoryName(exePath)!,
                Path.GetFileName(exePath),
                RuntimeInformation.ProcessArchitecture);
        })
        .AddSingleton(sp => new UpdateService(
            sp.GetRequiredService<UpdateChecker>(),
            sp.GetRequiredService<AppSettings>(),
            DeviceReportBuilder.AppVersion,
            TimeProvider.System,
            sp.GetRequiredService<UpdateInstaller>()))
        .AddSingleton<UpdateCoordinator>()
        .AddSingleton(sp => new DeviceUpdater(
            ApiClient(),
            DownloadClient(),
            sp.GetRequiredService<DeviceReaderHost>(),
            sp.GetRequiredService<DevicePrograms>(),
            RuntimeInformation.ProcessArchitecture));

    private static HttpClient ApiClient()
    {
        var http = new HttpClient();
        UpdateChecker.ConfigureClient(http, DeviceReportBuilder.AppVersion);
        return http;
    }

    private static HttpClient DownloadClient()
    {
        var http = new HttpClient();
        UpdateInstaller.ConfigureDownloadClient(http, DeviceReportBuilder.AppVersion);
        return http;
    }
}
