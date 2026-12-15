using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// The app's constructor: the real Windows HID stack. Kept in its own file so the test project, which has no
/// <see cref="WindowsHidTransport"/>, can compile the rest of the reader and pass a fake transport.
/// </summary>
internal sealed partial class LogitechBatteryReader
{
    public LogitechBatteryReader() : this(WindowsHidTransport.Instance) { }
}
