using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Request/response channel to a Logitech HID++ endpoint (a receiver or a directly connected device).
/// Requests go out as long reports; answers come back as long reports, HID++ 1.0 errors as short reports
/// on a separate collection, so both collections are read. Notifications that arrive in between are
/// skipped here; <see cref="LogitechBatteryReader"/> receives them on its own handles.
/// </summary>
internal sealed class HidppChannel : IHidppChannel, IDisposable
{
    public const byte DirectDeviceIndex = Hidpp.DirectDeviceIndex;
    public const byte SetRegister = Hidpp.SetRegister;
    public const byte GetRegister = Hidpp.GetRegister;

    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const byte Hidpp20Error = 0xFF;
    private const byte Hidpp10Error = 0x8F;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly IHidConnection _long;
    private readonly IHidConnection? _short;

    // Software id (low nibble of the address byte, 1..15), rotated per request so that a late reply
    // to an earlier, timed-out request is never taken for the answer to the current one. 0 is never
    // used: that marks notifications.
    private byte _softwareId;

    private HidppChannel(IHidConnection longCollection, IHidConnection? shortCollection)
    {
        _long = longCollection;
        _short = shortCollection;
    }

    public string Path => _long.Path;

    /// <summary>Opens the long collection and, when given, the short one; null if the long one can't be opened.</summary>
    public static HidppChannel? TryOpen(IHidTransport transport, string longPath, string? shortPath)
    {
        var longCollection = transport.TryOpen(longPath);
        if (longCollection is null) return null;
        var shortCollection = shortPath is null ? null : transport.TryOpen(shortPath);
        return new HidppChannel(longCollection, shortCollection);
    }

    /// <summary>Sends a HID++ 2.0 request and waits for its reply. Returns null on timeout.</summary>
    public Task<HidppReply?> RequestAsync(byte device, byte feature, byte function,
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
        return ExchangeAsync(_long, request, r => MatchFeatureReply(r, device, feature, address), token);
    }

    /// <summary>
    /// Reads (<see cref="GetRegister"/>) or writes (<see cref="SetRegister"/>) a HID++ 1.0 register of the
    /// receiver. Returns the three value bytes, or null on error, timeout or without a short collection.
    /// </summary>
    public async Task<byte[]?> RegisterAsync(byte subId, byte register, CancellationToken token, params byte[] value)
    {
        if (_short is null) return null;
        var request = new byte[7];
        request[0] = ShortReportId;
        request[1] = DirectDeviceIndex;
        request[2] = subId;
        request[3] = register;
        value.AsSpan(0, Math.Min(value.Length, 3)).CopyTo(request.AsSpan(4));
        var reply = await ExchangeAsync(_short, request, r => MatchRegisterReply(r, subId, register), token)
            .ConfigureAwait(false);
        return reply is { IsError: false } ok ? ok.Parameters : null;
    }

    private async Task<HidppReply?> ExchangeAsync(IHidConnection target, byte[] request, Func<byte[], HidppReply?> match,
        CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(RequestTimeout);

        var reads = new List<Task<HidppReply>> { ReadMatchingAsync(_long, match, cts.Token) };
        if (_short is not null) reads.Add(ReadMatchingAsync(_short, match, cts.Token));

        try
        {
            await target.WriteAsync(request, cts.Token).ConfigureAwait(false);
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
            // The losing reads end with whatever the handle throws when cancelled or closed under them;
            // none of that may replace the real result (or exception) of the exchange.
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private static async Task<HidppReply> ReadMatchingAsync(IHidConnection collection, Func<byte[], HidppReply?> match,
        CancellationToken token)
    {
        while (true)
        {
            var report = await collection.ReadAsync(token).ConfigureAwait(false);
            if (report.Length >= 7 && match(report) is HidppReply reply) return reply;
        }
    }

    private static HidppReply? MatchFeatureReply(byte[] r, byte device, byte feature, byte address)
    {
        if (r[1] != device) return null;
        if (r[0] == LongReportId && r[2] == feature && r[3] == address) return HidppReply.Ok(r[4..]);
        if (r[0] == LongReportId && r[2] == Hidpp20Error && r[3] == feature && r[4] == address) return HidppReply.Fail(r[5]);
        if (r[0] == ShortReportId && r[2] == Hidpp10Error && r[3] == feature && r[4] == address) return HidppReply.Fail(r[5]);
        return null;
    }

    private static HidppReply? MatchRegisterReply(byte[] r, byte subId, byte register)
    {
        if (r[0] != ShortReportId || r[1] != DirectDeviceIndex) return null;
        if (r[2] == subId && r[3] == register) return HidppReply.Ok(r[4..7]);
        if (r[2] == Hidpp10Error && r[3] == subId && r[4] == register) return HidppReply.Fail(r[5]);
        return null;
    }

    public void Dispose()
    {
        _long.Dispose();
        _short?.Dispose();
    }
}
