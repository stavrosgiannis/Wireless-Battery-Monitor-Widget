using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// One supported product in a vendor's device table: which HID collection to talk to and which
/// <see cref="IHidBatteryProtocol"/> reads it. A new model of a known protocol is one more entry. What differs
/// between models of one protocol (report layout, address, receiver or cable) is a protocol instance of its own
/// with its own id, so an entry carries no protocol-specific data.
/// </summary>
/// <param name="ProductId">USB product id of the collection's device (dongle or base station for wireless products).</param>
/// <param name="Name">Display name of the wireless device behind it.</param>
/// <param name="Protocol">The <see cref="IHidBatteryProtocol.Id"/> that reads it.</param>
/// <param name="UsagePage">Usage page of the collection the protocol talks to.</param>
/// <param name="Usage">Usage of that collection.</param>
/// <param name="Support">Whether someone confirmed that this model reads correctly.</param>
internal sealed record DeviceDescriptor(
    ushort VendorId,
    ushort ProductId,
    string Name,
    DeviceKind Kind,
    string Protocol,
    ushort UsagePage,
    ushort Usage,
    SupportLevel Support = SupportLevel.Untested)
{
    /// <summary>How the wireless device reaches the collection: a USB receiver (default) or a base station.</summary>
    public ConnectionType Connection { get; init; } = ConnectionType.UsbReceiver;
}

/// <summary>How well a table entry is confirmed.</summary>
internal enum SupportLevel
{
    /// <summary>Taken from protocol documentation or another project; nobody has confirmed it with this app yet.</summary>
    Untested,
    /// <summary>A user confirmed it with this app (e.g. in a device request issue).</summary>
    Community,
    /// <summary>Tested by the maintainer on real hardware.</summary>
    Verified,
}
