using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>What the device report reads about a HID collection: its report sizes and the device's names. No reports are exchanged.</summary>
internal static class NativeHid
{
    public const uint FILE_SHARE_READ = 0x1;
    public const uint FILE_SHARE_WRITE = 0x2;
    public const uint OPEN_EXISTING = 3;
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
