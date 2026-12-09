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
    private readonly FileStream _stream;

    private HidDevice(string path, FileStream stream, int inputLength, int outputLength)
    {
        Path = path;
        _stream = stream;
        InputReportLength = inputLength;
        OutputReportLength = outputLength;
    }

    public string Path { get; }

    /// <summary>Input report size including the report id byte.</summary>
    public int InputReportLength { get; }

    /// <summary>Output report size including the report id byte.</summary>
    public int OutputReportLength { get; }

    /// <summary>Returns the interface paths of all present HID collections that match <paramref name="filter"/>.</summary>
    public static async Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter)
    {
        string selector = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(filter.UsagePage, filter.Usage);
        var infos = await DeviceInformation.FindAllAsync(selector);
        return infos.Select(i => i.Id).Where(filter.Matches).ToList();
    }

    /// <summary>Opens the collection for shared read/write access. Returns null if that is not possible.</summary>
    public static HidDevice? TryOpen(string path)
    {
        var handle = NativeHid.CreateFile(path, NativeHid.GENERIC_READ | NativeHid.GENERIC_WRITE,
            NativeHid.FILE_SHARE_READ | NativeHid.FILE_SHARE_WRITE, 0, NativeHid.OPEN_EXISTING,
            NativeHid.FILE_FLAG_OVERLAPPED, 0);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        if (!NativeHid.TryGetReportLengths(handle, out int input, out int output))
        {
            handle.Dispose();
            return null;
        }

        try
        {
            var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);
            return new HidDevice(path, stream, input, output);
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
        var buffer = new byte[OutputReportLength];
        report.Span[..Math.Min(report.Length, buffer.Length)].CopyTo(buffer);
        await _stream.WriteAsync(buffer, token).ConfigureAwait(false);
    }

    /// <summary>Reads the next input report (including the report id byte).</summary>
    public async Task<byte[]> ReadAsync(CancellationToken token)
    {
        var buffer = new byte[InputReportLength];
        int read = await _stream.ReadAsync(buffer, token).ConfigureAwait(false);
        if (read == 0) throw new IOException("HID device returned no data (removed?).");
        return read == buffer.Length ? buffer : buffer[..read];
    }

    public void Dispose() => _stream.Dispose();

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
