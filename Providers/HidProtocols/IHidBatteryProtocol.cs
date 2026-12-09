using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// The bytes of one vendor protocol: the status request and how to read its reply. Pure functions, no I/O
/// and no state, so a protocol is tested with recorded reports alone; <see cref="HidProtocolReader"/> does the
/// talking. A protocol only ever sends queries: never a command that changes a device setting.
/// </summary>
internal interface IHidBatteryProtocol
{
    /// <summary>Stable id that device table entries name in <see cref="DeviceDescriptor.Protocol"/>.</summary>
    string Id { get; }

    /// <summary>The output report that asks for the battery status (starts with the report id).</summary>
    byte[] StatusRequest(DeviceDescriptor device);

    /// <summary>True when <paramref name="report"/> is the answer to <see cref="StatusRequest"/>.</summary>
    bool IsStatusReply(DeviceDescriptor device, byte[] report);

    /// <summary>The wireless device described by a status reply; null when it is switched off or out of range.</summary>
    /// <param name="path">HID path of the collection; used as the device id.</param>
    WirelessDevice? ToDevice(DeviceDescriptor device, string path, byte[] reply);

    /// <summary>The bytes of a status reply that matter, to tell whether a reply seen by a listener brings news.</summary>
    byte[] Fingerprint(DeviceDescriptor device, byte[] reply);

    /// <summary>True for an answer to another query (e.g. from the vendor's own software), which carries no news.</summary>
    bool IsOtherReply(DeviceDescriptor device, byte[] report);
}
