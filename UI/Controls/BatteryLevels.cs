namespace Wireless_Battery_Monitor_Widget.UI.Controls;

/// <summary>
/// When a battery counts as low (orange) or critical (red). Low is the user's warning threshold
/// ("Warnen, wenn Akku unter"); critical is half of it, at least 5 %, so with the default of 20 %:
/// orange at 20 % and below, red at 10 % and below.
/// </summary>
public sealed record BatteryLevels(int Low)
{
    private const int MinCritical = 5;

    public static readonly BatteryLevels Default = new(20);

    public int Critical => Math.Max(MinCritical, Low / 2);

    public bool IsLow(int percent) => percent <= Low;

    public bool IsCritical(int percent) => percent <= Critical;
}
