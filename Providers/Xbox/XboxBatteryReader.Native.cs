namespace Wireless_Battery_Monitor_Widget.Providers.Xbox;

/// <summary>The app's reader on the real XInput (kept apart so the tests compile the reader without the native calls).</summary>
internal sealed partial class XboxBatteryReader
{
    public XboxBatteryReader() : this(XInputNative.Instance) { }
}
