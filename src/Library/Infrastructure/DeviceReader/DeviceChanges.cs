using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

/// <summary>Tells when a USB or Bluetooth device arrives or leaves.</summary>
internal interface IDeviceChanges
{
    /// <summary>
    /// <paramref name="onChange"/> gets the interface path of every change, on a thread that must not be blocked,
    /// until the result is disposed.
    /// </summary>
    IDisposable Watch(Action<string> onChange);
}

/// <summary>
/// The one CM_Register_Notification of the process, for the interfaces of every device class (a Bluetooth headset
/// has no HID one). Registered with the first watcher and kept until the process ends: CM_Unregister_Notification
/// must not run on a notification thread, and an idle registration costs nothing. Windows calls back on a thread of
/// its own, one notification after the other.
/// </summary>
internal sealed unsafe partial class WindowsDeviceChanges : IDeviceChanges
{
    private const uint CR_SUCCESS = 0;
    private const uint CM_NOTIFY_FILTER_FLAG_ALL_INTERFACE_CLASSES = 1;
    private const int CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE = 0;
    private const uint CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL = 0;
    private const uint CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL = 1;
    /// <summary>CM_NOTIFY_EVENT_DATA: FilterType, Reserved, then DeviceInterface.ClassGuid and .SymbolicLink.</summary>
    private const int SymbolicLinkOffset = 4 + 4 + 16;

    private static readonly Lock Gate = new();
    private static Action<string>[] s_watchers = [];
    private static nint s_registration;

    public IDisposable Watch(Action<string> onChange)
    {
        lock (Gate)
        {
            s_watchers = [.. s_watchers, onChange];
            if (s_registration == 0) s_registration = Register();
        }
        return new Subscription(onChange);
    }

    private static nint Register()
    {
        var filter = new CmNotifyFilter
        {
            Size = (uint)sizeof(CmNotifyFilter),
            Flags = CM_NOTIFY_FILTER_FLAG_ALL_INTERFACE_CLASSES,
            FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
        };
        uint result = CM_Register_Notification(&filter, 0, &OnNotification, out nint registration);
        if (result == CR_SUCCESS) return registration;
        AppLog.Warn("Devices", $"CM_Register_Notification failed (CONFIGRET 0x{result:X}); changes are found by polling");
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnNotification(nint registration, nint context, uint action, nint eventData, uint eventDataSize)
    {
        try
        {
            if (action is CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL or CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL
                && eventDataSize > SymbolicLinkOffset
                && Marshal.PtrToStringUni(eventData + SymbolicLinkOffset) is { Length: > 0 } path)
            {
                foreach (var watcher in Volatile.Read(ref s_watchers)) watcher(path);
            }
        }
        catch (Exception ex)
        {
            // Nothing may escape into Windows' notification thread.
            AppLog.Error("Devices", $"Notification failed: {ex}");
        }
        return 0; // ERROR_SUCCESS
    }

    private sealed class Subscription(Action<string> onChange) : IDisposable
    {
        public void Dispose()
        {
            lock (Gate) s_watchers = [.. s_watchers.Where(w => w != onChange)];
        }
    }

    /// <summary>CM_NOTIFY_FILTER with the DeviceInterface member of its union (the union's largest member is
    /// DeviceInstance.InstanceId, WCHAR[MAX_DEVICE_ID_LEN = 200]). The class GUID must be empty for all classes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 416)]
    private struct CmNotifyFilter
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(8)] public int FilterType;
        [FieldOffset(12)] public uint Reserved;
        [FieldOffset(16)] public Guid ClassGuid;
    }

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Register_Notification(CmNotifyFilter* filter, nint context,
        delegate* unmanaged[Stdcall]<nint, nint, uint, nint, uint, uint> callback, out nint registration);
}
