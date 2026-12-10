using Wireless_Battery_Monitor_Widget.Interop;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>One monitor with a taskbar, for the monitor dropdown of "Widget-Position".</summary>
/// <param name="Id">Stable monitor id, as stored in the settings.</param>
/// <param name="Label">"24G1WG4 · 1920 × 1080 · Hauptbildschirm".</param>
internal sealed record MonitorChoice(string Id, string Label, bool IsPrimary)
{
    /// <summary>Every monitor that has a taskbar (all of them, unless "show taskbar on all displays" is off), primary first.</summary>
    public static List<MonitorChoice> FindAll()
    {
        var friendly = Native.GetMonitorFriendlyNames();
        var choices = new List<MonitorChoice>();
        int index = 0;
        foreach (var taskbar in Taskbars.FindAll())
        {
            index++;
            var info = taskbar.MonitorInfo;
            string name = friendly.TryGetValue(info.DeviceName, out var n) ? n : Strings.Format("MonitorFallbackName", index);
            string label = $"{name} · {info.Bounds.Width} × {info.Bounds.Height}";
            if (info.IsPrimary) label += $" · {Strings.Get("MonitorPrimary")}";
            choices.Add(new MonitorChoice(Taskbars.StableMonitorId(taskbar), label, info.IsPrimary));
        }
        return choices;
    }

    public override string ToString() => Label;
}
