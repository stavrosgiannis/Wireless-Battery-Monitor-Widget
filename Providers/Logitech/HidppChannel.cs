using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>Reply to a HID++ request: either the 16 parameter bytes or an error code.</summary>
internal readonly record struct HidppReply(bool IsError, byte ErrorCode, byte[] Parameters)
{
    public static HidppReply Ok(byte[] parameters) => new(false, 0, parameters);
    public static HidppReply Fail(byte code) => new(true, code, []);
}

/// <summary>
/// Request/response channel to a Logitech HID++ endpoint (a receiver or a directly connected device).
/// Requests go out as long reports; answers come back as long reports, HID++ 1.0 errors as short reports
/// on a separate collection, so both collections are read.
/// </summary>
internal sealed class HidppChannel : IDisposable
{
    public const byte DirectDeviceIndex = 0xFF;

    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const byte Hidpp20Error = 0xFF;
    private const byte Hidpp10Error = 0x8F;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly HidDevice _long;
    private readonly HidDevice? _short;

    // Software id (low nibble of the address byte, 1..15), rotated per request so that a late reply
    // to an earlier, timed-out request is never taken for the answer to the current one.
    private byte _softwareId;

    private HidppChannel(HidDevice longCollection, HidDevice? shortCollection)
    {
        _long = longCollection;
        _short = shortCollection;
    }

    public string Path => _long.Path;

    public static HidppChannel? TryOpen(string longPath, string? shortPath)
    {
        var longCollection = HidDevice.TryOpen(longPath);
        if (longCollection is null) return null;
        var shortCollection = shortPath is null ? null : HidDevice.TryOpen(shortPath);
        return new HidppChannel(longCollection, shortCollection);
    }

    /// <summary>Sends a request and waits for its reply. Returns null on timeout.</summary>
    public async Task<HidppReply?> RequestAsync(byte device, byte feature, byte function,
        CancellationToken token, params byte[] parameters)
    {
        _softwareId = (byte)(_softwareId % 15 + 1);
        byte address = (byte)((function << 4) | _softwareId);
        var request = new byte[4 + parameters.Length];
        request[0] = LongReportId;
        request[1] = device;
        request[2] = feature;
        request[3] = address;
        parameters.CopyTo(request, 4);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(RequestTimeout);

        var reads = new List<Task<HidppReply>> { ReadMatchingAsync(_long, device, feature, address, cts.Token) };
        if (_short is not null) reads.Add(ReadMatchingAsync(_short, device, feature, address, cts.Token));

        try
        {
            await _long.WriteAsync(request, cts.Token).ConfigureAwait(false);
            var first = await Task.WhenAny(reads).ConfigureAwait(false);
            return await first.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // timed out
        }
        finally
        {
            cts.Cancel();
            try { await Task.WhenAll(reads).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        }
    }

    private static async Task<HidppReply> ReadMatchingAsync(HidDevice collection, byte device, byte feature,
        byte address, CancellationToken token)
    {
        while (true)
        {
            var report = await collection.ReadAsync(token).ConfigureAwait(false);
            if (Match(report, device, feature, address) is HidppReply reply) return reply;
        }
    }

    private static HidppReply? Match(byte[] r, byte device, byte feature, byte address)
    {
        if (r.Length < 7 || r[1] != device) return null;
        if (r[0] == LongReportId && r[2] == feature && r[3] == address) return HidppReply.Ok(r[4..]);
        if (r[0] == LongReportId && r[2] == Hidpp20Error && r[3] == feature && r[4] == address) return HidppReply.Fail(r[5]);
        if (r[0] == ShortReportId && r[2] == Hidpp10Error && r[3] == feature && r[4] == address) return HidppReply.Fail(r[5]);
        return null;
    }

    public void Dispose()
    {
        _long.Dispose();
        _short?.Dispose();
    }
}
