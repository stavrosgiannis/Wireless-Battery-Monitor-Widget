using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// The bytes of one vendor protocol: the queries to send and how to read their replies. Pure functions, no
/// I/O and no state, so a protocol is tested with recorded reports alone; <see cref="HidProtocolReader"/> does
/// the talking. A protocol only ever sends queries: never a command that changes a device setting.
/// </summary>
/// <remarks>
/// Reports reach a protocol the way hidapi (and so HeadsetControl) hands them out: a device without numbered
/// reports gets no leading zero report id (see <see cref="HidReport.Normalize"/>). Requests are written as given,
/// the first byte being the report id (0 for a device without numbered reports).
/// </remarks>
internal interface IHidBatteryProtocol
{
    /// <summary>Stable id that device table entries name in <see cref="DeviceDescriptor.Protocol"/>.</summary>
    string Id { get; }

    /// <summary>The queries for one reading, sent in this order; each waits for its reply.</summary>
    IReadOnlyList<HidQuery> Queries(DeviceDescriptor device);

    /// <summary>The wireless device described by the replies; null when it is switched off or out of range.</summary>
    /// <param name="path">HID path of the collection; used as the device id.</param>
    /// <param name="replies">One reply per query, in the order of <see cref="Queries"/>; fewer when a query's
    /// <see cref="HidQuery.StopIf"/> ended the reading early.</param>
    WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies);

    /// <summary>The bytes of one reply that matter, to tell whether a reply seen by a listener brings news.</summary>
    byte[] Fingerprint(DeviceDescriptor device, byte[] reply);

    /// <summary>True for a report that carries no news (an answer to another program's other query, a keep-alive).</summary>
    bool IsOtherReply(DeviceDescriptor device, byte[] report);

    /// <summary>
    /// True when a device that stops answering is still there, only asleep (a mouse after a few idle minutes):
    /// the reader then keeps showing the last reading as long as the collection is present.
    /// </summary>
    bool KeepLastWhenSilent => false;
}

/// <summary>One query: the output report to send and how to recognize its reply among other input reports.</summary>
/// <param name="StopIf">True for a reply after which the remaining queries are pointless (e.g. "headset offline");
/// <see cref="IHidBatteryProtocol.ToDevice"/> then gets only the replies so far.</param>
internal sealed record HidQuery(byte[] Request, Func<byte[], bool> IsReply, Func<byte[], bool>? StopIf = null)
{
    /// <summary>Output / input reports (default) or a feature report exchange.</summary>
    public HidQueryKind Kind { get; init; } = HidQueryKind.Output;

    /// <summary>Feature and polled queries: how long the device needs before each get.</summary>
    public TimeSpan ReplyDelay { get; init; }

    /// <summary>Feature queries: how often to ask while the device answers "busy" (a reply <see cref="IsReply"/> rejects);
    /// polled queries: how many input reports to get before giving up.</summary>
    public int Tries { get; init; } = 1;

    /// <summary>Polled queries: the id of the input report to get.</summary>
    public byte ReplyReportId { get; init; }

    /// <summary>
    /// For a query whose bytes depend on earlier answers (an index the device reported): builds the query that is
    /// actually sent from the replies so far, just before it is sent. This record is then only a template: its
    /// <see cref="Request"/> holds zeros where the device's values go, and its <see cref="IsReply"/> is what a
    /// listener uses to recognize the answer among other reports.
    /// </summary>
    public Func<IReadOnlyList<byte[]>, HidQuery>? Resolve { get; init; }

    /// <summary>The query to send after <paramref name="replies"/>: the one <see cref="Resolve"/> builds, or this one.</summary>
    public HidQuery For(IReadOnlyList<byte[]> replies) => Resolve is { } resolve ? resolve(replies) : this;
}

/// <summary>How a query reaches the device.</summary>
internal enum HidQueryKind
{
    /// <summary>The request is written as an output report; the reply is read from the input reports.</summary>
    Output,
    /// <summary>
    /// The request is sent as a feature report, then the reply is fetched as a feature report with the same
    /// report id. Needs no read access, so it also works on the mouse / keyboard collections Windows keeps for itself.
    /// </summary>
    Feature,
    /// <summary>
    /// The request is written as an output report, then the device is asked for its input report
    /// <see cref="HidQuery.ReplyReportId"/> every <see cref="HidQuery.ReplyDelay"/> (HidD_GetInputReport) until one is
    /// the reply: for devices that hand out answers only on request (Audeze).
    /// </summary>
    PolledInput,
    /// <summary>
    /// Nothing is sent: the reply is the next input report <see cref="HidQuery.IsReply"/> accepts, for devices that
    /// stream their state on their own (game controllers). <see cref="HidQuery.Request"/> only names the report id.
    /// Such collections get no listener: they report hundreds of times a second.
    /// </summary>
    Input,
}

internal static class HidReport
{
    /// <summary>
    /// Drops the leading zero report id that Windows puts before the data of a device without numbered reports,
    /// so offsets are the same as in hidapi-based projects.
    /// </summary>
    public static byte[] Normalize(byte[] report) => report is [0, ..] ? report[1..] : report;

    /// <summary>True when <paramref name="report"/> is at least <paramref name="minLength"/> long and starts with <paramref name="prefix"/>.</summary>
    public static bool StartsWith(byte[] report, ReadOnlySpan<byte> prefix, int minLength = 0) =>
        report.Length >= Math.Max(minLength, prefix.Length) && report.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    /// <summary>The bytes at <paramref name="offsets"/> (0 past the end).</summary>
    public static byte[] Pick(byte[] report, params int[] offsets) =>
        [.. offsets.Select(o => o >= 0 && o < report.Length ? report[o] : (byte)0)];

    /// <summary><paramref name="raw"/> scaled from min..max to 0..100, clamped.</summary>
    public static int Percent(int raw, int min, int max) =>
        max <= min ? 0 : Math.Clamp((raw - min) * 100 / (max - min), 0, 100);
}
