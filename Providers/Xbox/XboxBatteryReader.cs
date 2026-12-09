using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;

namespace Wireless_Battery_Monitor_Widget.Providers.Xbox;

/// <summary>
/// Xbox controllers through XInput: Xbox 360 wireless controllers on the Xbox 360 wireless receiver, Xbox One, Series
/// X|S and Elite controllers on the Xbox Wireless Adapter, and those paired over Bluetooth. XInput only knows four
/// battery levels (empty, low, medium, full) and no charging state; a controller on its USB cable reports "wired"
/// without a level and is not shown (like any wired device). Over Bluetooth, newer controllers also report an exact
/// level to Windows: the Bluetooth provider shows them under the same name, and the merge keeps one entry.
/// Plain reader, read every 60 s: XInput has no change events.
/// </summary>
internal sealed class XboxBatteryReader(IXInput xinput) : IBatteryReader
{
    /// <summary>XInput serves four player slots.</summary>
    public const int Slots = 4;

    private const ushort MicrosoftVendorId = 0x045E;
    private const byte BatteryDisconnected = 0;
    private const byte BatteryWired = 1;

    public XboxBatteryReader() : this(XInputNative.Instance) { }

    public ProviderInfo Info { get; } = new("xbox", "Xbox (XInput)", ProviderCapabilities.None);

    public Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        var devices = new List<WirelessDevice>();
        for (int slot = 0; slot < Slots; slot++)
        {
            token.ThrowIfCancellationRequested();
            if (Read(slot) is { } device) devices.Add(device);
        }
        return Task.FromResult<IReadOnlyList<WirelessDevice>>(devices);
    }

    private WirelessDevice? Read(int slot)
    {
        if (xinput.GetPad(slot) is not { } pad) return null;
        var battery = xinput.GetBattery(slot);
        if (battery is { Type: BatteryDisconnected or BatteryWired }) return null;
        if (battery is null && !pad.Wireless) return null; // a wired pad that can't tell
        return ToDevice(slot, pad, battery);
    }

    /// <summary>The controller in <paramref name="slot"/>; <paramref name="battery"/> is a wireless one's (null: unknown).</summary>
    internal static WirelessDevice ToDevice(int slot, XInputPad pad, XInputBattery? battery)
    {
        var (connection, receiver) = ConnectionOf(pad);
        return new WirelessDevice($"xinput:{slot}", NameOf(pad), DeviceKind.Gamepad, connection,
            battery is null ? null : new BatteryState(Percent(battery.Level), IsCharging: null), receiver)
        {
            Unconfirmed = true,
        };
    }

    /// <summary>XInput's four levels as a percentage in the middle of each band (full: 100).</summary>
    internal static int Percent(byte level) => level switch
    {
        0 => 5,
        1 => 25,
        2 => 60,
        _ => 100,
    };

    /// <summary>The name Windows shows for the model (also over Bluetooth, so both entries merge); generic when unknown.</summary>
    internal static string NameOf(XInputPad pad)
    {
        if (pad.VendorId is not (MicrosoftVendorId or 0)) return "Controller (XInput)";
        return pad.ProductId switch
        {
            0x0291 or 0x02A1 or 0x0719 => "Xbox 360 Wireless Controller",
            0x02E3 => "Xbox Elite Wireless Controller",
            0x0B00 or 0x0B05 or 0x0B22 => "Xbox Elite Wireless Controller Series 2",
            0x0B0A or 0x0B0C or 0x0B21 => "Xbox Adaptive Controller",
            _ => "Xbox Wireless Controller",
        };
    }

    /// <summary>Bluetooth product ids (from SDL's usb_ids.h) are separate from the USB / adapter ones; anything else wireless is on a receiver.</summary>
    internal static (ConnectionType, string?) ConnectionOf(XInputPad pad) => pad.ProductId switch
    {
        0x02E0 or 0x02FD or 0x0B05 or 0x0B0C => (ConnectionType.BluetoothClassic, null),
        0x0B13 or 0x0B20 or 0x0B21 or 0x0B22 => (ConnectionType.BluetoothLe, null),
        0x0291 or 0x02A1 or 0x0719 => (ConnectionType.UsbReceiver, "Xbox 360 Wireless Receiver"),
        0 => (ConnectionType.UsbReceiver, null),
        _ => (ConnectionType.UsbReceiver, "Xbox Wireless Adapter"),
    };
}
