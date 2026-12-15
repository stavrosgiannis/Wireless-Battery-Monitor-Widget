namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>Reply to a HID++ request: either the parameter bytes or an error code.</summary>
internal readonly record struct HidppReply(bool IsError, byte ErrorCode, byte[] Parameters)
{
    public static HidppReply Ok(byte[] parameters) => new(false, 0, parameters);
    public static HidppReply Fail(byte code) => new(true, code, []);
}

/// <summary>Request / response access to one HID++ endpoint (<see cref="HidppChannel"/>; tests use a fake).</summary>
internal interface IHidppChannel
{
    /// <summary>Interface path of the endpoint's long-report collection.</summary>
    string Path { get; }

    /// <summary>Sends a HID++ 2.0 request and waits for its reply. Returns null on timeout.</summary>
    Task<HidppReply?> RequestAsync(byte device, byte feature, byte function, CancellationToken token, params byte[] parameters);

    /// <summary>
    /// Reads or writes a HID++ 1.0 register of the receiver. Returns the three value bytes, or null on error,
    /// timeout or when the endpoint can't do it.
    /// </summary>
    Task<byte[]?> RegisterAsync(byte subId, byte register, CancellationToken token, params byte[] value);
}

/// <summary>HID++ addressing constants shared by the channel and the endpoint reader.</summary>
internal static class Hidpp
{
    /// <summary>Device index of a directly connected device (and of the receiver itself).</summary>
    public const byte DirectDeviceIndex = 0xFF;

    /// <summary>HID++ 1.0 register access (receivers): sub ids of the short request.</summary>
    public const byte SetRegister = 0x80;
    public const byte GetRegister = 0x81;
}
