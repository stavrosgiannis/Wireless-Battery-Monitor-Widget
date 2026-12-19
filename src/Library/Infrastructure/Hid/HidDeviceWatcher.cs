using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// Reports HID collections that match one of the given filters as they arrive or leave. All watchers of the
/// process share one configuration manager notification for the whole HID interface class
/// (<see cref="HidClassNotification"/>): Windows pushes it, so neither an idle watcher nor starting one costs
/// anything. (Before, every reader ran a DeviceWatcher per usage page / usage; the 19 of them cost about 2 s of
/// CPU at app start.) Collections present at start are not reported; callers read the present devices themselves.
/// </summary>
internal sealed class HidDeviceWatcher : IDisposable
{
    private readonly HidDeviceFilter[] _filters;
    private int _started;
    private volatile bool _disposed;

    public HidDeviceWatcher(params HidDeviceFilter[] filters) => _filters = filters;

    /// <summary>Raised on a background thread.</summary>
    public event EventHandler<HidDeviceChange>? Changed;

    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) == 1) return;
        HidClassNotification.Subscribe(this);
    }

    /// <summary>
    /// True when <paramref name="path"/> belongs to one of <paramref name="filters"/>: vendor and product ids on the
    /// path, and the usage page / usage when known. A collection whose usage can't be read (one that just left and
    /// was never seen before) is reported on its ids alone: a needless re-read costs little, a missed change more.
    /// </summary>
    internal static bool Matches(IReadOnlyList<HidDeviceFilter> filters, string path, (ushort UsagePage, ushort Usage)? usage) =>
        filters.Any(f => f.Matches(path) && (usage is null || usage == (f.UsagePage, f.Usage)));

    /// <summary>One arrival or removal of any HID collection, from <see cref="HidClassNotification"/>.</summary>
    internal void OnChange(string path, bool arrived, (ushort UsagePage, ushort Usage)? usage)
    {
        if (_disposed || !Matches(_filters, path, usage)) return;
        try
        {
            Changed?.Invoke(this, new HidDeviceChange(path, arrived));
        }
        catch (Exception ex)
        {
            AppLog.Error("HidWatcher", $"Handler failed: {ex}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        HidClassNotification.Unsubscribe(this);
    }
}

/// <summary>
/// The one CM_Register_Notification of the process for HID interface arrivals and removals, registered with the
/// first <see cref="HidDeviceWatcher"/> and kept until the process ends (CM_Unregister_Notification must not run on
/// a notification thread, and an idle registration costs nothing). Windows calls back on a thread of its own, one
/// notification after the other; the watchers' handlers only schedule reads.
/// </summary>
internal static unsafe partial class HidClassNotification
{
    private const uint CR_SUCCESS = 0;
    private const int CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE = 0;
    private const uint CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL = 0;
    private const uint CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL = 1;
    /// <summary>CM_NOTIFY_EVENT_DATA: FilterType, Reserved, then DeviceInterface.ClassGuid and .SymbolicLink.</summary>
    private const int SymbolicLinkOffset = 4 + 4 + 16;

    private static readonly Lock Gate = new();
    private static HidDeviceWatcher[] s_watchers = [];
    private static nint s_registration;

    public static void Subscribe(HidDeviceWatcher watcher)
    {
        lock (Gate)
        {
            s_watchers = [.. s_watchers, watcher];
            // A failed registration is tried again with the next watcher; until then the readers' polls find changes.
            if (s_registration == 0) s_registration = Register();
        }
    }

    public static void Unsubscribe(HidDeviceWatcher watcher)
    {
        lock (Gate) s_watchers = [.. s_watchers.Where(w => !ReferenceEquals(w, watcher))];
    }

    private static nint Register()
    {
        var filter = new CmNotifyFilter
        {
            Size = (uint)sizeof(CmNotifyFilter),
            FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
            ClassGuid = HidInterfaces.ClassGuid,
        };
        uint result = CM_Register_Notification(&filter, 0, &OnNotification, out nint registration);
        if (result == CR_SUCCESS) return registration;
        AppLog.Warn("HidWatcher", $"CM_Register_Notification failed (CONFIGRET 0x{result:X}); HID changes are found by polling");
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnNotification(nint registration, nint context, uint action, nint eventData, uint eventDataSize)
    {
        try
        {
            bool arrived = action == CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL;
            if ((arrived || action == CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL) && eventDataSize > SymbolicLinkOffset
                && Marshal.PtrToStringUni(eventData + SymbolicLinkOffset) is { Length: > 0 } path)
            {
                Dispatch(path, arrived);
            }
        }
        catch (Exception ex)
        {
            // Nothing may escape into Windows' notification thread.
            AppLog.Error("HidWatcher", $"Notification failed: {ex}");
        }
        return 0; // ERROR_SUCCESS
    }

    private static void Dispatch(string path, bool arrived)
    {
        var watchers = Volatile.Read(ref s_watchers);
        if (watchers.Length == 0) return;
        // An arrived collection's usage is read now; a removed one can't be read any more, only remembered.
        (ushort, ushort)? usage = arrived && HidInterfaces.TryGetUsage(path, out var read) ? read : HidInterfaces.KnownUsage(path);
        foreach (var watcher in watchers) watcher.OnChange(path, arrived, usage);
    }

    /// <summary>CM_NOTIFY_FILTER with the DeviceInterface member of its union (the union's largest member is
    /// DeviceInstance.InstanceId, WCHAR[MAX_DEVICE_ID_LEN = 200]).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 416)]
    internal struct CmNotifyFilter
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
