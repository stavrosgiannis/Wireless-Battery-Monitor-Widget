namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>The app's constructor, on the Windows Bluetooth APIs (not linked into the tests).</summary>
internal sealed partial class BluetoothBatteryProvider
{
    /// <summary>Used by the DI container (the only public constructor).</summary>
    public BluetoothBatteryProvider() : this(new WindowsBluetoothSource(), TimeProvider.System)
    {
    }
}
