using System.Globalization;
using System.Text.RegularExpressions;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Major.Minor.Patch of a release tag ("v1.2.3") or of the running app's version ("1.2.3",
/// "1.2.3-dev.4", "1.2.3+abc"). Only the three numbers are compared: a dev build "1.2.3-dev.4" is built
/// 4 commits after v1.2.3 (build/Versioning.targets), so it counts as 1.2.3 and is only outdated by
/// v1.2.4 or later.
/// </summary>
public readonly partial record struct ReleaseVersion(int Major, int Minor, int Patch) : IComparable<ReleaseVersion>
{
    /// <summary>"0.0.0-dev": built without any v* tag, so there is nothing sensible to compare with.</summary>
    public bool IsUnknown => Major == 0 && Minor == 0 && Patch == 0;

    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var match = VersionPattern().Match(text.Trim());
        if (!match.Success
            || !int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(match.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int minor)
            || !int.TryParse(match.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int patch))
            return false;
        version = new ReleaseVersion(major, minor, patch);
        return true;
    }

    public int CompareTo(ReleaseVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major)
        : Minor != other.Minor ? Minor.CompareTo(other.Minor)
        : Patch.CompareTo(other.Patch);

    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) < 0;
    public static bool operator >=(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) <= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    // Optional "v", three numbers, then the end or a pre-release / build suffix ("-dev.4", "+abc").
    [GeneratedRegex(@"^[vV]?(\d{1,9})\.(\d{1,9})\.(\d{1,9})(?:[-+].*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
