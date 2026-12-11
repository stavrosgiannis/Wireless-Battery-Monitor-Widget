using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class ReleaseInfoTests
{
    /// <summary>A real answer of GET /repos/…/releases/latest for v1.1.3 (body and uploaders removed).</summary>
    private static ReleaseInfo Recorded() =>
        ReleaseInfo.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Services", "Data", "github-release-v1.1.3.json")))!;

    [Fact]
    public void Reads_version_and_downloads_of_the_recorded_answer()
    {
        var release = Recorded();

        Assert.Equal(new ReleaseVersion(1, 1, 3), release.Version);
        Assert.Equal(5, release.Assets.Count);
        var zip = Assert.Single(release.Assets, a => a.Name == "WirelessBatteryMonitor-1.1.3-win-x64.zip");
        Assert.Equal(67598193, zip.Size);
        Assert.Equal("bdd8ec7d578ed0589adb0af4a96df95001b23fd6e67c756987a6a8e0bd1790f5", zip.Sha256);
        Assert.Equal(
            "https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/download/v1.1.3/WirelessBatteryMonitor-1.1.3-win-x64.zip",
            zip.Url.AbsoluteUri);
    }

    [Theory]
    [InlineData(UpdatePackageKind.Portable, Architecture.X64, "WirelessBatteryMonitor-1.1.3-win-x64.zip")]
    [InlineData(UpdatePackageKind.Portable, Architecture.Arm64, "WirelessBatteryMonitor-1.1.3-win-arm64.zip")]
    [InlineData(UpdatePackageKind.Msix, Architecture.X64, "WirelessBatteryMonitor-1.1.3-win-x64.msix")]
    [InlineData(UpdatePackageKind.Msix, Architecture.Arm64, "WirelessBatteryMonitor-1.1.3-win-arm64.msix")]
    public void Picks_the_package_for_this_app(UpdatePackageKind kind, Architecture architecture, string expected) =>
        Assert.Equal(expected, Recorded().FindPackage(kind, architecture)?.Name);

    [Theory]
    [InlineData(Architecture.X86)]
    [InlineData(Architecture.Arm)]
    public void Has_no_package_for_other_architectures(Architecture architecture) =>
        Assert.Null(Recorded().FindPackage(UpdatePackageKind.Portable, architecture));

    [Fact]
    public void Leaves_out_downloads_from_elsewhere()
    {
        var release = ReleaseInfo.Parse("""
            {"tag_name":"v2.0.0","assets":[
              {"name":"WirelessBatteryMonitor-2.0.0-win-x64.zip","size":1,"browser_download_url":"https://example.com/WirelessBatteryMonitor-2.0.0-win-x64.zip"},
              {"name":"WirelessBatteryMonitor-2.0.0-win-x64.zip","size":1,"browser_download_url":"https://github.com/someone/else/releases/download/v2.0.0/WirelessBatteryMonitor-2.0.0-win-x64.zip"}
            ]}
            """);

        Assert.NotNull(release);
        Assert.Empty(release.Assets);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"md5:abc\"")]
    [InlineData("\"sha256:tooshort\"")]
    public void A_missing_or_odd_digest_is_no_checksum(string? digest)
    {
        string field = digest is null ? "" : $"\"digest\":{digest},";
        var release = ReleaseInfo.Parse($$"""
            {"tag_name":"v2.0.0","assets":[{"name":"a.zip","size":1,{{field}}
             "browser_download_url":"https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/download/v2.0.0/a.zip"}]}
            """);

        Assert.Null(Assert.Single(release!.Assets).Sha256);
    }

    [Theory]
    [InlineData("""{"tag_name":"v2.0.0","draft":true}""")]
    [InlineData("""{"tag_name":"v2.0.0","prerelease":true}""")]
    [InlineData("""{"tag_name":"nightly"}""")]
    [InlineData("not json")]
    public void Rejects_what_is_no_release(string json) => Assert.Null(ReleaseInfo.Parse(json));
}
