using Wireless_Battery_Monitor_Widget.Services.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class IssueLinkTests
{
    private const string Marker = "\n… (truncated; copy the full report from the app)";

    private static Dictionary<string, string> Query(Uri uri) => uri.Query.TrimStart('?').Split('&')
        .Select(p => p.Split('=', 2))
        .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

    [Fact]
    public void Short_report_goes_into_every_field_unchanged()
    {
        var report = new DeviceReport("1.2.3", "Windows 11 26100", "HID 046D:C547\nBluetooth: none");
        var uri = IssueLink.Build(report, "Support for G Pro X", "G Pro X Superlight");
        var query = Query(uri);

        Assert.StartsWith(IssueLink.RepositoryUrl + "/issues/new?", uri.AbsoluteUri);
        Assert.Equal("device-request.yml", query["template"]);
        Assert.Equal("Support for G Pro X", query["title"]);
        Assert.Equal("G Pro X Superlight", query["device"]);
        Assert.Equal("1.2.3", query["app-version"]);
        Assert.Equal("Windows 11 26100", query["windows"]);
        Assert.Equal(report.Diagnostics, query["diagnostics"]);
        Assert.Equal("Device: G Pro X Superlight\n" + report.ToText(), query["body"]);
    }

    [Fact]
    public void Empty_device_still_has_the_device_line()
    {
        var report = new DeviceReport("1", "W", "D");
        Assert.StartsWith("Device: \n", Query(IssueLink.Build(report, "t", ""))["body"]);
    }

    [Fact]
    public void Special_characters_are_escaped()
    {
        var uri = IssueLink.Build(new DeviceReport("1", "W", "a&b=c#d"), "Mouse & Keyboard #1", "ä/ö?");
        var query = Query(uri);
        Assert.Equal("Mouse & Keyboard #1", query["title"]);
        Assert.Equal("ä/ö?", query["device"]);
        Assert.Equal("a&b=c#d", query["diagnostics"]);
    }

    [Fact]
    public void Long_report_is_cut_at_a_line_end_and_stays_under_7000_characters()
    {
        var lines = Enumerable.Range(1, 2000).Select(i => $"HID 046D:{i:X4} usage FF00/0002 · Logitech product line {i}").ToList();
        var report = new DeviceReport("1.0.0", "Windows 11", string.Join('\n', lines));

        var uri = IssueLink.Build(report, "Request", "Device");
        Assert.True(uri.AbsoluteUri.Length <= 7000, $"URL is {uri.AbsoluteUri.Length} characters long");

        string diagnostics = Query(uri)["diagnostics"];
        Assert.EndsWith(Marker, diagnostics);
        var kept = diagnostics[..^Marker.Length].Split('\n');
        Assert.True(kept.Length > 10);
        Assert.Equal(lines.Take(kept.Length), kept);
    }
}
