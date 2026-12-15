using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Catalog;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;
using Wireless_Battery_Monitor_Widget.Providers.Xbox;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// Composition root for the battery side of the app. A table-driven HID vendor is one entry in
/// <see cref="HidVendors.All"/>; a provider with its own code is one line in <see cref="AddBatteryProviders"/>.
/// The monitor and the UI pick them up from the container.
/// </summary>
internal static class ProviderRegistration
{
    public static IServiceCollection AddBatteryProviders(this IServiceCollection services) => services
        .AddSingleton<IHidTransport>(WindowsHidTransport.Instance)
        .AddProvider<BluetoothBatteryProvider>()
        .AddSingleton<IBatteryProvider>(sp =>
            new ReaderBatteryProvider(new LogitechBatteryReader(sp.GetRequiredService<IHidTransport>())))
        .AddHidVendors()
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

    /// <summary>One shared <see cref="Providers.HidProtocols.HidProtocolReader"/> provider per <see cref="HidVendors.All"/> entry, in that order.</summary>
    private static IServiceCollection AddHidVendors(this IServiceCollection services)
    {
        foreach (var vendor in HidVendors.All)
            services.AddSingleton<IBatteryProvider>(sp =>
                new ReaderBatteryProvider(vendor.CreateReader(sp.GetRequiredService<IHidTransport>())));
        return services;
    }
}
