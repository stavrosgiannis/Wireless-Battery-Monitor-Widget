using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

namespace Wireless_Battery_Monitor_Widget.Services.Devices;

/// <summary>The search in <c>SectionCompatibility</c>: which supported device families fit a query.</summary>
public static class DeviceSearch
{
    /// <summary>
    /// BatteryHub reads every mouse and keyboard of these brands with one protocol, so its list names no models.
    /// Common series as search help, not a complete list.
    /// </summary>
    private static readonly Dictionary<string, string> Series = new()
    {
        ["Logitech"] = "G502 X PLUS LIGHTSPEED, G PRO X SUPERLIGHT 2, PRO Wireless, SUPERSTRIKE, G305, G309, G703, G903, G604, G705, "
            + "G915 X TKL, G515, MX Master 3S 4, MX Anywhere, MX Keys Mini, MX Mechanical, MX Ergo, Lift, Signature M650, "
            + "POP Mouse Keys, M720 Triathlon, K850",
        ["Razer"] = "DeathAdder V2 V3 V4 Pro HyperSpeed, Viper Ultimate V2 V3 V4 Pro, Basilisk Ultimate V3 V4 Pro X, Naga Pro V2, "
            + "Cobra Pro, Orochi V2, Pro Click, BlackWidow V3 V4 Pro, DeathStalker V2 Pro",
    };

    /// <summary>
    /// Families whose name, notes or series contain every word of <paramref name="query"/>; the ones whose name does
    /// come first.
    /// </summary>
    public static IReadOnlyList<DeviceFamily> Find(IReadOnlyList<DeviceFamily> families, string query)
    {
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        return
        [
            .. families
                .Where(f => ContainsAll($"{f.Name} {f.Notes} {Series.GetValueOrDefault(f.Name)}", words))
                .OrderByDescending(f => ContainsAll(f.Name, words)), // stable: otherwise in BatteryHub's order
        ];
    }

    private static bool ContainsAll(string text, string[] words) =>
        words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
}
