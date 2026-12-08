namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>
/// One taskbar: the primary one (Shell_TrayWnd, with the tray) or the one of another monitor
/// (Shell_SecondaryTrayWnd, usually only the clock). Rectangles are physical pixels.
/// </summary>
/// <param name="IsVisible">Shown and completely on its monitor; an auto-hidden taskbar is moved (almost) off-screen.</param>
internal sealed record Taskbar(
    nint Hwnd,
    Native.RECT Bounds,
    nint Monitor,
    Native.MonitorDetails MonitorInfo,
    uint Dpi,
    bool IsVisible)
{
    /// <summary>Physical pixels per DIP on this taskbar's monitor.</summary>
    public double Scale => Dpi / 96.0;

    public bool IsPrimary => MonitorInfo.IsPrimary;

    public bool Contains(Native.POINT point) =>
        point.X >= Bounds.Left && point.X < Bounds.Right && point.Y >= Bounds.Top && point.Y < Bounds.Bottom;
}

internal static class Taskbars
{
    private static readonly Dictionary<string, string> s_stableIds = [];

    /// <summary>All taskbars, primary first. Found anew every time, so Explorer restarts and display changes are picked up.</summary>
    public static List<Taskbar> FindAll()
    {
        var taskbars = new List<Taskbar>();
        Add(taskbars, Native.FindWindow("Shell_TrayWnd", null));
        for (nint hwnd = 0; (hwnd = Native.FindWindowEx(0, hwnd, "Shell_SecondaryTrayWnd", null)) != 0;)
            Add(taskbars, hwnd);
        return taskbars;
    }

    private static void Add(List<Taskbar> taskbars, nint hwnd)
    {
        if (hwnd == 0 || !Native.GetWindowRect(hwnd, out var rect)) return;
        nint monitor = Native.MonitorFromWindow(hwnd);
        if (!Native.TryGetMonitorInfo(monitor, out var info)) return;
        var m = info.Bounds;
        bool visible = Native.IsWindowVisible(hwnd) && rect.Width > 0 && rect.Height > 0
            && rect.Left >= m.Left && rect.Right <= m.Right && rect.Top >= m.Top && rect.Bottom <= m.Bottom;
        taskbars.Add(new Taskbar(hwnd, rect, monitor, info, Native.GetDpiForWindow(hwnd), visible));
    }

    /// <summary>The taskbar under <paramref name="point"/>, else the one on the monitor that contains it.</summary>
    public static Taskbar? At(IReadOnlyList<Taskbar> taskbars, Native.POINT point)
    {
        foreach (var taskbar in taskbars)
            if (taskbar.Contains(point)) return taskbar;
        nint monitor = Native.MonitorFromPoint(point);
        return taskbars.FirstOrDefault(t => t.Monitor == monitor);
    }

    /// <summary>The taskbar on the monitor with this stable id (see <see cref="StableMonitorId"/>), if any.</summary>
    public static Taskbar? OnMonitor(IReadOnlyList<Taskbar> taskbars, string monitorId) =>
        taskbars.FirstOrDefault(t => StableMonitorId(t) == monitorId);

    /// <summary>Stable id of the taskbar's monitor; cached per device name (the lookup asks the display driver).</summary>
    public static string StableMonitorId(Taskbar taskbar)
    {
        string device = taskbar.MonitorInfo.DeviceName;
        if (!s_stableIds.TryGetValue(device, out var id))
            s_stableIds[device] = id = Native.GetMonitorStableId(device);
        return id;
    }

    /// <summary>Forgets cached monitor ids, e.g. after monitors were connected or disconnected.</summary>
    public static void ForgetMonitorIds() => s_stableIds.Clear();
}
