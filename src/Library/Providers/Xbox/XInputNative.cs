using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Providers.Xbox;

/// <summary>
/// XInput 1.4 (xinput1_4.dll, in Windows since 8). The vendor and product id come from XInputGetCapabilitiesEx,
/// which the DLL exports only by ordinal 108 (the same call SDL uses to tell controller models apart); without it the
/// reader falls back to a generic name.
/// </summary>
internal sealed partial class XInputNative : IXInput
{
    public static XInputNative Instance { get; } = new();

    private const uint ErrorSuccess = 0;
    private const byte DevTypeGamepad = 0;
    private const ushort CapsWireless = 0x0002;

    private bool _exMissing;

    public XInputPad? GetPad(int userIndex)
    {
        try
        {
            if (!_exMissing)
            {
                try
                {
                    if (XInputGetCapabilitiesEx(1, (uint)userIndex, 0, out var ex) != ErrorSuccess) return null;
                    return new XInputPad(ex.Capabilities.SubType, (ex.Capabilities.Flags & CapsWireless) != 0, ex.VendorId, ex.ProductId);
                }
                catch (EntryPointNotFoundException)
                {
                    _exMissing = true;
                }
            }
            if (XInputGetCapabilities((uint)userIndex, 0, out var caps) != ErrorSuccess) return null;
            return new XInputPad(caps.SubType, (caps.Flags & CapsWireless) != 0, 0, 0);
        }
        catch (DllNotFoundException)
        {
            return null;
        }
    }

    public XInputBattery? GetBattery(int userIndex)
    {
        try
        {
            return XInputGetBatteryInformation((uint)userIndex, DevTypeGamepad, out var info) == ErrorSuccess
                ? new XInputBattery(info.BatteryType, info.BatteryLevel)
                : null;
        }
        catch (DllNotFoundException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Capabilities
    {
        public byte Type;
        public byte SubType;
        public ushort Flags;
        // XINPUT_GAMEPAD (12 bytes) and XINPUT_VIBRATION (4 bytes): not needed.
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
        public ushort LeftMotor, RightMotor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CapabilitiesEx
    {
        public Capabilities Capabilities;
        public ushort VendorId;
        public ushort ProductId;
        public ushort ProductVersion;
        public ushort Unknown1;
        public uint Unknown2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BatteryInformation
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [LibraryImport("xinput1_4.dll")]
    private static partial uint XInputGetCapabilities(uint userIndex, uint flags, out Capabilities capabilities);

    [LibraryImport("xinput1_4.dll", EntryPoint = "#108")]
    private static partial uint XInputGetCapabilitiesEx(uint reserved, uint userIndex, uint flags, out CapabilitiesEx capabilities);

    [LibraryImport("xinput1_4.dll")]
    private static partial uint XInputGetBatteryInformation(uint userIndex, byte devType, out BatteryInformation information);
}
