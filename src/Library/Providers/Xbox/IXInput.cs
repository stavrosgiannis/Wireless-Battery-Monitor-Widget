namespace Wireless_Battery_Monitor_Widget.Providers.Xbox;

/// <summary>
/// The two XInput calls the Xbox reader needs, per player slot (0..3). <see cref="XInputNative"/> is the real one
/// (xinput1_4.dll, part of Windows); tests pass a fake.
/// </summary>
internal interface IXInput
{
    /// <summary>The controller in <paramref name="userIndex"/>; null when the slot is empty.</summary>
    XInputPad? GetPad(int userIndex);

    /// <summary>The gamepad battery of the controller in <paramref name="userIndex"/>; null when XInput can't tell.</summary>
    XInputBattery? GetBattery(int userIndex);
}

/// <summary>What XInput says about a connected controller.</summary>
/// <param name="SubType">XINPUT_DEVSUBTYPE_* (1 = gamepad).</param>
/// <param name="Wireless">XINPUT_CAPS_WIRELESS is set.</param>
/// <param name="VendorId">USB vendor id from XInputGetCapabilitiesEx; 0 when Windows doesn't offer it.</param>
/// <param name="ProductId">USB product id from XInputGetCapabilitiesEx; 0 when unknown.</param>
internal sealed record XInputPad(byte SubType, bool Wireless, ushort VendorId, ushort ProductId);

/// <summary>XINPUT_BATTERY_INFORMATION.</summary>
/// <param name="Type">BATTERY_TYPE_*: 0 disconnected, 1 wired, 2 alkaline, 3 NiMH, 0xFF unknown.</param>
/// <param name="Level">BATTERY_LEVEL_*: 0 empty, 1 low, 2 medium, 3 full.</param>
internal sealed record XInputBattery(byte Type, byte Level);
