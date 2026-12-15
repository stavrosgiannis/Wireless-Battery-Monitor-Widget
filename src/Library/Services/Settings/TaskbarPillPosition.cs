namespace Wireless_Battery_Monitor_Widget.Services.Settings;

public enum TaskbarEdge
{
    Left,
    Right,
}

/// <summary>
/// Where the user dragged the taskbar pill: the monitor whose taskbar it is on (stable id, see
/// <c>Taskbars.StableMonitorId</c>; null or unknown means the primary monitor) and the distance in
/// DIPs from the nearer taskbar edge to the pill's edge on that side. Stored this way, the position
/// survives resolution and DPI changes, and a wider pill (more devices) grows away from the anchored edge.
/// </summary>
public sealed record TaskbarPillPosition(TaskbarEdge Anchor, double OffsetDip, string? MonitorId = null)
{
    /// <summary>Window left edge in physical pixels, kept inside the taskbar.</summary>
    public int ToWindowLeft(int taskbarLeft, int taskbarRight, int width, double scale)
    {
        int offset = (int)Math.Round(OffsetDip * scale);
        int left = Anchor == TaskbarEdge.Left ? taskbarLeft + offset : taskbarRight - offset - width;
        return ClampLeft(left, taskbarLeft, taskbarRight, width);
    }

    /// <summary>The position of a window at <paramref name="left"/>, anchored to the nearer edge.</summary>
    public static TaskbarPillPosition FromWindowLeft(
        int left, int width, int taskbarLeft, int taskbarRight, double scale, string? monitorId)
    {
        int toLeft = Math.Max(0, left - taskbarLeft);
        int toRight = Math.Max(0, taskbarRight - (left + width));
        return toLeft <= toRight
            ? new(TaskbarEdge.Left, toLeft / scale, monitorId)
            : new(TaskbarEdge.Right, toRight / scale, monitorId);
    }

    /// <summary>Keeps a window of <paramref name="width"/> completely inside the taskbar (left edge wins if too wide).</summary>
    public static int ClampLeft(int left, int taskbarLeft, int taskbarRight, int width) =>
        Math.Max(taskbarLeft, Math.Min(left, taskbarRight - width));
}
