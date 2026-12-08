using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>Monitors: which one a window or point is on, its bounds, work area, DPI and a stable id.</summary>
internal static partial class Native
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint MONITORINFOF_PRIMARY = 1;
    private const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;
    private const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>A monitor's bounds and work area (physical pixels) and its GDI device name (\\.\DISPLAYn).</summary>
    public readonly record struct MonitorDetails(RECT Bounds, RECT WorkArea, bool IsPrimary, string DeviceName);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [DllImport("user32.dll", EntryPoint = "MonitorFromWindow")]
    private static extern nint MonitorFromWindowNative(nint hWnd, uint flags);

    [DllImport("user32.dll", EntryPoint = "MonitorFromPoint")]
    private static extern nint MonitorFromPointNative(POINT point, uint flags);

    [DllImport("user32.dll", EntryPoint = "MonitorFromRect")]
    private static extern nint MonitorFromRectNative(in RECT rect, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFOEX info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE info, uint flags);

    [DllImport("shcore.dll", EntryPoint = "GetDpiForMonitor")]
    private static extern int GetDpiForMonitorNative(nint monitor, int type, out uint dpiX, out uint dpiY);

    /// <summary>The monitor the window is (mostly) on, or the nearest one.</summary>
    public static nint MonitorFromWindow(nint hWnd) => MonitorFromWindowNative(hWnd, MONITOR_DEFAULTTONEAREST);

    public static nint MonitorFromPoint(POINT point) => MonitorFromPointNative(point, MONITOR_DEFAULTTONEAREST);

    public static nint MonitorFromRect(RECT rect) => MonitorFromRectNative(rect, MONITOR_DEFAULTTONEAREST);

    public static bool TryGetMonitorInfo(nint monitor, out MonitorDetails details)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
        {
            details = default;
            return false;
        }
        details = new MonitorDetails(info.rcMonitor, info.rcWork, (info.dwFlags & MONITORINFOF_PRIMARY) != 0, info.szDevice ?? "");
        return true;
    }

    /// <summary>Effective DPI of a monitor (96 = 100 %).</summary>
    public static uint GetDpiForMonitor(nint monitor) =>
        GetDpiForMonitorNative(monitor, MDT_EFFECTIVE_DPI, out uint dpi, out _) >= 0 && dpi > 0 ? dpi : 96;

    /// <summary>
    /// Stable id of the physical monitor behind a GDI device name: its device interface path
    /// (\\?\DISPLAY#&lt;EDID id&gt;#…), which unlike \\.\DISPLAYn does not change when monitors are
    /// re-enumerated. Falls back to the device name.
    /// </summary>
    public static string GetMonitorStableId(string deviceName)
    {
        var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(deviceName, 0, ref device, EDD_GET_DEVICE_INTERFACE_NAME)
            && !string.IsNullOrEmpty(device.DeviceID)
            ? device.DeviceID
            : deviceName;
    }
}
