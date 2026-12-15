using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Enumeration;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// Minimal overlapped-I/O handle to one HID top-level collection (vendor-defined usage pages only;
/// Windows does not let user mode open mice or keyboards for reading).
/// </summary>
internal sealed class HidDevice : IHidConnection
{
    private readonly SafeFileHandle _handle;
    private readonly FileStream? _stream; // null for a features-only handle

    private HidDevice(string path, SafeFileHandle handle, FileStream? stream, int inputLength, int outputLength, int featureLength)
    {
        Path = path;
        _handle = handle;
        _stream = stream;
        InputReportLength = inputLength;
        OutputReportLength = outputLength;
        FeatureReportLength = featureLength;
    }

    public string Path { get; }

    /// <summary>Input report size including the report id byte.</summary>
    public int InputReportLength { get; }

    /// <summary>Output report size including the report id byte.</summary>
    public int OutputReportLength { get; }

    /// <summary>Feature report size including the report id byte (0: the collection has none).</summary>
    public int FeatureReportLength { get; }

    /// <summary>Returns the interface paths of all present HID collections that match <paramref name="filter"/>.</summary>
    public static async Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter)
    {
        string selector = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(filter.UsagePage, filter.Usage);
        var infos = await DeviceInformation.FindAllAsync(selector);
        return infos.Select(i => i.Id).Where(filter.Matches).ToList();
    }

    /// <summary>Opens the collection for shared read/write access. Returns null if that is not possible.</summary>
    public static HidDevice? TryOpen(string path) => TryOpen(path, HidOpenMode.ReadWrite);

    /// <summary>
    /// Opens the collection. <see cref="HidOpenMode.FeaturesOnly"/> opens it without read / write access, which
    /// Windows also allows for mice and keyboards: only feature reports can be exchanged then.
    /// </summary>
    public static HidDevice? TryOpen(string path, HidOpenMode mode)
    {
        bool features = mode == HidOpenMode.FeaturesOnly;
        var handle = NativeHid.CreateFile(path, features ? 0 : NativeHid.GENERIC_READ | NativeHid.GENERIC_WRITE,
            NativeHid.FILE_SHARE_READ | NativeHid.FILE_SHARE_WRITE, 0, NativeHid.OPEN_EXISTING,
            features ? 0 : NativeHid.FILE_FLAG_OVERLAPPED, 0);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        if (!NativeHid.TryGetReportLengths(handle, out int input, out int output, out int feature)
            || (features ? feature <= 0 : input <= 0 || output <= 0))
        {
            handle.Dispose();
            return null;
        }

        if (features) return new HidDevice(path, handle, null, input, output, feature);
        try
        {
            var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);
            return new HidDevice(path, handle, stream, input, output, feature);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            handle.Dispose();
            return null;
        }
    }

    /// <summary>Writes one output report. <paramref name="report"/> starts with the report id and is zero-padded.</summary>
    public async Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken token)
    {
        var stream = _stream ?? throw new IOException("Opened for feature reports only.");
        var buffer = new byte[OutputReportLength];
        report.Span[..Math.Min(report.Length, buffer.Length)].CopyTo(buffer);
        await stream.WriteAsync(buffer, token).ConfigureAwait(false);
    }

    /// <summary>Reads the next input report (including the report id byte).</summary>
    public async Task<byte[]> ReadAsync(CancellationToken token)
    {
        var stream = _stream ?? throw new IOException("Opened for feature reports only.");
        var buffer = new byte[InputReportLength];
        int read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
        if (read == 0) throw new IOException("HID device returned no data (removed?).");
        return read == buffer.Length ? buffer : buffer[..read];
    }

    /// <summary>Sends one feature report (report id first, zero-padded). Runs on a pool thread: the call blocks.</summary>
    public Task SetFeatureAsync(ReadOnlyMemory<byte> report, CancellationToken token)
    {
        var buffer = new byte[FeatureReportLength];
        report.Span[..Math.Min(report.Length, buffer.Length)].CopyTo(buffer);
        return Task.Run(() =>
        {
            if (!NativeHid.SetFeature(_handle, buffer)) throw new IOException($"HidD_SetFeature failed ({Marshal.GetLastWin32Error()}).");
        }, token);
    }

    /// <summary>Gets one feature report (including the report id byte).</summary>
    public Task<byte[]> GetFeatureAsync(byte reportId, CancellationToken token)
    {
        var buffer = new byte[FeatureReportLength];
        buffer[0] = reportId;
        return Task.Run(() =>
        {
            if (!NativeHid.GetFeature(_handle, buffer)) throw new IOException($"HidD_GetFeature failed ({Marshal.GetLastWin32Error()}).");
            return buffer;
        }, token);
    }

    /// <summary>Gets the current input report with this id (including the report id byte).</summary>
    public Task<byte[]> GetInputReportAsync(byte reportId, CancellationToken token)
    {
        var buffer = new byte[InputReportLength];
        buffer[0] = reportId;
        return Task.Run(() =>
        {
            if (!NativeHid.GetInputReport(_handle, buffer)) throw new IOException($"HidD_GetInputReport failed ({Marshal.GetLastWin32Error()}).");
            return buffer;
        }, token);
    }

    public void Dispose()
    {
        if (_stream is not null) _stream.Dispose();
        else _handle.Dispose();
    }

    internal static class NativeHid
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x1;
        public const uint FILE_SHARE_WRITE = 0x2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        private struct HidpCaps
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string fileName, uint access, uint share, nint security,
            uint creation, uint flags, nint template);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint preparsedData);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(nint preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(nint preparsedData, out HidpCaps caps);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_SetFeature(SafeFileHandle device, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetFeature(SafeFileHandle device, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetInputReport(SafeFileHandle device, byte[] buffer, int length);

        public static bool GetInputReport(SafeFileHandle device, byte[] buffer) => HidD_GetInputReport(device, buffer, buffer.Length);

        public static bool SetFeature(SafeFileHandle device, byte[] buffer) => HidD_SetFeature(device, buffer, buffer.Length);

        public static bool GetFeature(SafeFileHandle device, byte[] buffer) => HidD_GetFeature(device, buffer, buffer.Length);

        public static bool TryGetReportLengths(SafeFileHandle handle, out int input, out int output) =>
            TryGetReportLengths(handle, out input, out output, out _) && input > 0 && output > 0;

        /// <summary>Input, output and feature report sizes (including the report id byte; 0: none).</summary>
        public static bool TryGetReportLengths(SafeFileHandle handle, out int input, out int output, out int feature)
        {
            input = output = feature = 0;
            if (!HidD_GetPreparsedData(handle, out nint data)) return false;
            try
            {
                if (HidP_GetCaps(data, out var caps) != HIDP_STATUS_SUCCESS) return false;
                input = caps.InputReportByteLength;
                output = caps.OutputReportByteLength;
                feature = caps.FeatureReportByteLength;
                return true;
            }
            finally
            {
                HidD_FreePreparsedData(data);
            }
        }

        private const int MaxHidStringBytes = 254; // USB string descriptors hold at most 126 characters

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetManufacturerString(SafeFileHandle device, byte[] buffer, int length);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetProductString(SafeFileHandle device, byte[] buffer, int length);

        public static string? ManufacturerString(SafeFileHandle device) =>
            ReadString(buffer => HidD_GetManufacturerString(device, buffer, buffer.Length));

        public static string? ProductString(SafeFileHandle device) =>
            ReadString(buffer => HidD_GetProductString(device, buffer, buffer.Length));

        private static string? ReadString(Func<byte[], bool> read)
        {
            var buffer = new byte[MaxHidStringBytes + 2];
            if (!read(buffer)) return null;
            string text = System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
            return text.Length > 0 ? text : null;
        }
    }
}
