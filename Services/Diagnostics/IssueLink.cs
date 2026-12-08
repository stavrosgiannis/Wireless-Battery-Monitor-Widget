namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>
/// The "new issue" link for a device request, prefilled from a <see cref="DeviceReport"/>.
/// It fills the issue form .github/ISSUE_TEMPLATE/device-request.yml through its field ids, and also
/// carries title and body, which GitHub uses when that form does not exist (yet). Long reports are cut
/// so the URL stays under <see cref="MaxUrlLength"/>; the full text can always be copied instead.
/// </summary>
public static class IssueLink
{
    public const string RepositoryUrl = "https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget";
    public const string Template = "device-request.yml";
    private const int MaxUrlLength = 7000;
    private const string TruncatedMarker = "\n… (truncated; copy the full report from the app)";

    /// <param name="device">What the user searched for (the missing device), may be empty.</param>
    public static Uri Build(DeviceReport report, string title, string device)
    {
        string baseUrl = $"{RepositoryUrl}/issues/new?template={Template}"
            + $"&title={Escape(title)}"
            + $"&device={Escape(device)}"
            + $"&app-version={Escape(report.AppVersion)}"
            + $"&windows={Escape(report.WindowsVersion)}";

        // The diagnostics go twice: into the form field and into the plain body (fallback).
        int budgetPerCopy = Math.Max(0, (MaxUrlLength - baseUrl.Length - "&diagnostics=&body=".Length) / 2);
        string diagnostics = FitEscaped(report.Diagnostics, budgetPerCopy);
        string body = FitEscaped(BodyText(report, device), budgetPerCopy);
        return new Uri($"{baseUrl}&diagnostics={diagnostics}&body={body}");
    }

    private static string BodyText(DeviceReport report, string device) =>
        (device.Length > 0 ? $"Device: {device}\n" : "Device: \n") + report.ToText();

    /// <summary>The escaped text, cut at a line end so that its escaped form fits <paramref name="maxLength"/>.</summary>
    private static string FitEscaped(string text, int maxLength)
    {
        string escaped = Escape(text);
        if (escaped.Length <= maxLength) return escaped;

        var lines = text.Split('\n').ToList();
        while (lines.Count > 0)
        {
            lines.RemoveAt(lines.Count - 1);
            escaped = Escape(string.Join('\n', lines) + TruncatedMarker);
            if (escaped.Length <= maxLength) return escaped;
        }
        return "";
    }

    private static string Escape(string text) => Uri.EscapeDataString(text);
}
