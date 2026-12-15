namespace Wireless_Battery_Monitor_Widget.Core.Devices;

/// <summary>Snapshot of one connected physical wireless device, as reported by a battery provider.</summary>
/// <param name="Id">Stable id of the device, unique across providers (endpoint id, HID path, …).</param>
/// <param name="Name">Display name.</param>
/// <param name="Battery">Main battery; null when the provider could not read a level.</param>
/// <param name="ReceiverName">Receiver family for <see cref="ConnectionType.UsbReceiver"/> (LIGHTSPEED, Unifying, Bolt).</param>
public sealed record WirelessDevice(
    string Id,
    string Name,
    DeviceKind Kind,
    ConnectionType Connection,
    BatteryState? Battery,
    string? ReceiverName = null)
{
    /// <summary>Further batteries of the device, e.g. a spare battery in a charging slot.</summary>
    public ValueList<ExtraBattery> ExtraBatteries { get; init; } = ValueList<ExtraBattery>.Empty;

    /// <summary>
    /// True when nobody has confirmed yet that this model reads correctly (its protocol comes from documentation
    /// or another project); the UI says so, so a wrong value is reported instead of trusted.
    /// </summary>
    public bool Unconfirmed { get; init; }
}

/// <summary>Charge level of one battery.</summary>
/// <param name="Percent">0..100.</param>
/// <param name="IsCharging">True/false when the device reports it; null when it can't tell (e.g. Bluetooth).</param>
public sealed record BatteryState(int Percent, bool? IsCharging);

/// <summary>A battery besides the device's main one.</summary>
public sealed record ExtraBattery(ExtraBatteryKind Kind, BatteryState State);

public enum ExtraBatteryKind
{
    /// <summary>Spare battery in a base station's charging slot (SteelSeries Arctis Nova Pro).</summary>
    ChargingSlot,
    /// <summary>Charging case of true wireless earbuds.</summary>
    ChargingCase,
}
