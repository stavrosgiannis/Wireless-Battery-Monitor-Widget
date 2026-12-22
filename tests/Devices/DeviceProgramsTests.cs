using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using Wireless_Battery_Monitor_Widget.Tests.Services;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public sealed class DeviceProgramsTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDeviceReaders _readers;

    public DeviceProgramsTests() => _readers = new(_temp.Path);

    public void Dispose() => _temp.Dispose();

    private DevicePrograms Programs => _readers.Programs;

    [Fact]
    public void Nothing_there_is_an_empty_list() => Assert.Empty(Programs.Find());

    [Fact]
    public void The_newest_comes_first_by_number_not_by_text()
    {
        _readers.AddBundled("2026.9.30.2359");
        _readers.AddDownload("2026.12.15.2152");
        _readers.AddDownload("2026.12.15.930");

        Assert.Equal(["2026.12.15.2152", "2026.12.15.930", "2026.9.30.2359"], Programs.Find().Select(p => p.Version.ToString()));
    }

    [Fact]
    public void Of_the_same_version_the_bundled_one_comes_first()
    {
        _readers.AddDownload("2026.12.15.2152");
        string bundled = _readers.AddBundled("2026.12.15.2152");

        Assert.Equal(bundled, Programs.Find()[0].Path);
    }

    [Theory]
    [InlineData("WirelessBatteryMonitor.Devices-p2-2026.12.15.2152.exe")] // another protocol
    [InlineData("WirelessBatteryMonitor.Devices-p1-2026.12.15.2152.exe.part")] // a download that runs
    [InlineData("WirelessBatteryMonitor.Devices-p1-2026.12.exe")]
    [InlineData("something.exe")]
    public void Other_files_are_ignored(string name)
    {
        TempFolder.WriteFiles(Programs.DownloadDir, new Dictionary<string, string> { [name] = "" });

        Assert.Empty(Programs.Find());
    }

    [Fact]
    public void Replaced_downloads_are_deleted_and_newer_ones_kept()
    {
        string old = _readers.AddDownload("2026.12.1.0"), same = _readers.AddDownload("2026.12.15.2152"), newer = _readers.AddDownload("2027.1.1.0");
        string bundled = _readers.AddBundled("2026.12.15.2152");

        Programs.DeleteDownloadsReplacedBy(new(new Version(2026, 12, 15, 2152), bundled));

        Assert.Equal([false, false, true, true], new[] { old, same, newer, bundled }.Select(File.Exists));
    }

    [Fact]
    public void A_download_is_found_under_the_name_it_is_saved_as()
    {
        var version = new Version(2026, 12, 15, 2152);
        TempFolder.WriteFiles(Programs.DownloadDir, new Dictionary<string, string> { [Path.GetFileName(Programs.DownloadPath(version))] = "" });

        Assert.Equal(version, Assert.Single(Programs.Find()).Version);
        Assert.Equal("WirelessBatteryMonitor.Devices-p1-2026.12.15.2152-win-arm64.exe", DevicePrograms.AssetName(version, "arm64"));
    }
}
