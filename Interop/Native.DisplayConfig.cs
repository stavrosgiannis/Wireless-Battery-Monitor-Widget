using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>Friendly monitor names ("24G1WG4", from the EDID) through the DisplayConfig API.</summary>
internal static partial class Native
{
    private const uint QDC_ONLY_ACTIVE_PATHS = 2;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
    private const int ERROR_SUCCESS = 0;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const int PathInfoSize = 72;  // DISPLAYCONFIG_PATH_INFO
    private const int ModeInfoSize = 64;  // DISPLAYCONFIG_MODE_INFO

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public uint type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string monitorDevicePath;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, byte[] paths, ref uint modeCount,
        byte[] modes, nint topologyId);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetSourceName(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME info);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetTargetName(ref DISPLAYCONFIG_TARGET_DEVICE_NAME info);

    /// <summary>
    /// GDI device name (\\.\DISPLAYn) → the monitor's friendly name, for every active display path whose
    /// monitor reports one. Empty when the API fails (e.g. in a remote session).
    /// </summary>
    public static Dictionary<string, string> GetMonitorFriendlyNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!TryQueryActivePaths(out var paths, out int count)) return names;

        for (int i = 0; i < count; i++)
        {
            var span = paths.AsSpan(i * PathInfoSize, PathInfoSize);
            var sourceAdapter = MemoryMarshal.Read<LUID>(span[0..8]);
            uint sourceId = MemoryMarshal.Read<uint>(span[8..12]);
            var targetAdapter = MemoryMarshal.Read<LUID>(span[20..28]);
            uint targetId = MemoryMarshal.Read<uint>(span[28..32]);

            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
            {
                header = Header(DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(), sourceAdapter, sourceId),
                viewGdiDeviceName = "",
            };
            var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
            {
                header = Header(DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME, Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(), targetAdapter, targetId),
                monitorFriendlyDeviceName = "",
                monitorDevicePath = "",
            };
            if (GetSourceName(ref source) != ERROR_SUCCESS || GetTargetName(ref target) != ERROR_SUCCESS) continue;
            if (!string.IsNullOrWhiteSpace(target.monitorFriendlyDeviceName))
                names.TryAdd(source.viewGdiDeviceName, target.monitorFriendlyDeviceName.Trim());
        }
        return names;
    }

    private static DISPLAYCONFIG_DEVICE_INFO_HEADER Header(uint type, int size, LUID adapter, uint id) =>
        new() { type = type, size = (uint)size, adapterId = adapter, id = id };

    /// <summary>The active display paths as raw DISPLAYCONFIG_PATH_INFO records (the display set can change between the two calls).</summary>
    private static bool TryQueryActivePaths(out byte[] paths, out int count)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != ERROR_SUCCESS) break;
            paths = new byte[pathCount * PathInfoSize];
            var modes = new byte[modeCount * ModeInfoSize];
            int result = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, 0);
            if (result == ERROR_SUCCESS)
            {
                count = (int)pathCount;
                return true;
            }
            if (result != ERROR_INSUFFICIENT_BUFFER) break;
        }
        paths = [];
        count = 0;
        return false;
    }
}
