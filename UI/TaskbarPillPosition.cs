using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI;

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

/// <summary>Loads and saves the user's <see cref="TaskbarPillPosition"/>; none saved means the default place.</summary>
public sealed class TaskbarPillPositionSettings(ISettingsStore store)
{
    private const string AnchorKey = "TaskbarPill.Anchor";
    private const string OffsetKey = "TaskbarPill.OffsetDip";
    private const string MonitorKey = "TaskbarPill.Monitor";

    public TaskbarPillPosition? Load()
    {
        if (!store.TryGet<string>(AnchorKey, out var anchorText)
            || !Enum.TryParse<TaskbarEdge>(anchorText, out var anchor)
            || !Enum.IsDefined(anchor)
            || !store.TryGet<double>(OffsetKey, out var offset)
            || !double.IsFinite(offset) || offset < 0)
            return null;
        string? monitor = store.TryGet<string>(MonitorKey, out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;
        return new TaskbarPillPosition(anchor, offset, monitor);
    }

    public void Save(TaskbarPillPosition position)
    {
        store.Set(AnchorKey, position.Anchor.ToString());
        store.Set(OffsetKey, position.OffsetDip);
        if (position.MonitorId is { } monitor) store.Set(MonitorKey, monitor);
        else store.Remove(MonitorKey);
    }

    public void Clear()
    {
        store.Remove(AnchorKey);
        store.Remove(OffsetKey);
        store.Remove(MonitorKey);
    }
}
