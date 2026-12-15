using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Everything the app knows about one table-driven HID vendor, in one place: the provider it becomes
/// (<see cref="CreateReader"/>), the device table and protocols the safety tests check, and the family of the
/// compatibility search its models go to. The list of all of them (Composition/HidVendors.cs) is the only
/// declaration of a vendor; registration, the query test and the search are derived from it, so a vendor
/// can't be read by the app without its queries being reviewed.
/// </summary>
/// <param name="Info">The provider's id (logs, <c>BatteryMonitor.Providers</c>), display name and capabilities.</param>
/// <param name="Table">One <see cref="DeviceDescriptor"/> per product id and collection.</param>
/// <param name="Protocols">A protocol for every <see cref="DeviceDescriptor.Protocol"/> in <paramref name="Table"/>.</param>
/// <param name="PollInterval">The reader's safety poll (short for devices that push nothing).</param>
/// <param name="Family">
/// The compatibility search family the models go to (<c>Catalog_&lt;Family&gt;_Title</c> / <c>_Detail</c> in the
/// .resw files). Usually the provider id; Logitech's headsets join the "logitech" family of the HID++ reader.
/// </param>
/// <param name="Keywords">Further search terms for the family (vendor, series, receiver names).</param>
internal sealed record HidVendor(
    ProviderInfo Info,
    IReadOnlyList<DeviceDescriptor> Table,
    IReadOnlyList<IHidBatteryProtocol> Protocols,
    TimeSpan PollInterval,
    string Family,
    IReadOnlyList<string> Keywords)
{
    /// <summary>The provider id (<see cref="ProviderInfo.Id"/>).</summary>
    public string Id => Info.Id;

    /// <summary>The shared <see cref="HidProtocolReader"/> for this vendor's table on <paramref name="transport"/>.</summary>
    public HidProtocolReader CreateReader(IHidTransport transport, TimeProvider? time = null) =>
        new(Info, Table, Protocols, transport, PollInterval, time: time);
}
