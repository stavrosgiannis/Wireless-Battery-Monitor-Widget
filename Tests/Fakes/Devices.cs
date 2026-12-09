using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>Short ways to make test devices.</summary>
internal static class Devices
{
    public static WirelessDevice Device(string id, int? percent = 50, bool? charging = false,
        DeviceKind kind = DeviceKind.Mouse, string? name = null) =>
        new(id, name ?? id, kind, ConnectionType.UsbReceiver,
            percent is { } p ? new BatteryState(p, charging) : null);
}
