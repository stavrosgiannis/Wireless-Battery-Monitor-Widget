using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;
using Wireless_Battery_Monitor_Widget.Providers.Audeze;
using Wireless_Battery_Monitor_Widget.Providers.Corsair;
using Wireless_Battery_Monitor_Widget.Providers.Epos;
using Wireless_Battery_Monitor_Widget.Providers.Razer;
using Wireless_Battery_Monitor_Widget.Providers.Sony;
using Wireless_Battery_Monitor_Widget.Providers.PlayStation;
using Wireless_Battery_Monitor_Widget.Providers.Xbox;
using Wireless_Battery_Monitor_Widget.Providers.HyperX;
using Wireless_Battery_Monitor_Widget.Providers.Jabra;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// Composition root for the battery side of the app. Adding a provider means one line in
/// <see cref="AddBatteryProviders"/>; the monitor and the UI pick it up from the container.
/// </summary>
internal static class ProviderRegistration
{
    public static IServiceCollection AddBatteryProviders(this IServiceCollection services) => services
        .AddProvider<BluetoothBatteryProvider>()
        .AddReader<LogitechBatteryReader>()
        .AddReader<LogitechHeadsetReader>()
        .AddReader<SteelSeriesBatteryReader>()
        .AddReader<HyperXBatteryReader>()
        .AddReader<CorsairBatteryReader>()
        .AddReader<RazerBatteryReader>()
        .AddReader<SonyBatteryReader>()
        .AddReader<EposBatteryReader>()
        .AddReader<AudezeBatteryReader>()
        .AddReader<JabraBatteryReader>()
        .AddReader<PlayStationBatteryReader>()
        .AddReader<XboxBatteryReader>()
        .AddSingleton<BatteryMonitor>();

    /// <summary>Registers a provider that schedules itself (watchers, push notifications).</summary>
    private static IServiceCollection AddProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider>(
        this IServiceCollection services)
        where TProvider : class, IBatteryProvider =>
        services.AddSingleton<IBatteryProvider, TProvider>();

    /// <summary>Registers a reader; a <see cref="ReaderBatteryProvider"/> schedules its reads (events, safety poll).</summary>
    private static IServiceCollection AddReader<TReader>(this IServiceCollection services)
        where TReader : class, IBatteryReader, new() =>
        services.AddSingleton<IBatteryProvider>(_ => new ReaderBatteryProvider(new TReader()));
}
