using System.Net;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Services.Updates;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public sealed class UpdateInstallerTests : IDisposable
{
    private static readonly ReleaseVersion V200 = new(2, 0, 0);
    private const string ZipName = "WirelessBatteryMonitor-2.0.0-win-x64.zip";
    private const string MsixName = "WirelessBatteryMonitor-2.0.0-win-x64.msix";

    private readonly TempFolder _temp = new();
    private readonly FakeHttpHandler _api = new();
    private readonly FakeHttpHandler _download = new();
    private readonly string _appDir;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] NewZip = FakePackage.Zip(new Dictionary<string, string>
    {
        [FakePackage.ExeName] = "new exe",
        ["App.dll"] = "new dll",
    });

    public UpdateInstallerTests()
    {
        _appDir = _temp.Combine("app");
        TempFolder.WriteFiles(_appDir, new Dictionary<string, string> { [FakePackage.ExeName] = "old exe" });
    }

    public void Dispose() => _temp.Dispose();

    private UpdateInstaller Installer(UpdatePackageKind kind = UpdatePackageKind.Portable, Architecture architecture = Architecture.X64)
    {
        var api = new HttpClient(_api);
        UpdateChecker.ConfigureClient(api, "1.1.3");
        var download = new HttpClient(_download);
        UpdateInstaller.ConfigureDownloadClient(download, "1.1.3");
        return new UpdateInstaller(new UpdateChecker(api), download, kind, _appDir, FakePackage.ExeName, architecture,
            tempDir: _temp.Combine("tmp"));
    }

    private void Release(params (string Name, byte[] Data, bool WithDigest)[] assets) =>
        _api.Respond(HttpStatusCode.OK, FakePackage.ReleaseJson("v2.0.0", assets));

    [Fact]
    public async Task Portable_downloads_checks_and_unpacks_next_to_the_app()
    {
        Release((ZipName, NewZip, true), (MsixName, [1, 2, 3], true));
        _download.Respond(HttpStatusCode.OK, NewZip);
        List<double> progress = [];

        var result = await Installer().PrepareAsync(V200, new SyncProgress(progress.Add), Ct);

        Assert.Null(result.Error);
        var prepared = Assert.IsType<PreparedUpdate>(result.Prepared);
        Assert.Equal(UpdatePackageKind.Portable, prepared.Kind);
        Assert.Equal(Path.Combine(_appDir, ".update", "app", FakePackage.ExeName), prepared.FilePath);
        Assert.Equal("new exe", File.ReadAllText(prepared.FilePath));
        Assert.False(File.Exists(Path.Combine(_appDir, ".update", "package.zip")));
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(_appDir, FakePackage.ExeName)));
        Assert.Equal(1.0, progress[^1]);

        Assert.Equal("https://api.github.com/repos/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/tags/v2.0.0",
            Assert.Single(_api.Requests).RequestUri!.AbsoluteUri);
        Assert.EndsWith("/releases/download/v2.0.0/" + ZipName, Assert.Single(_download.Requests).RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task A_download_that_does_not_match_the_checksum_is_discarded()
    {
        Release((ZipName, NewZip, true));
        var tampered = NewZip.ToArray();
        tampered[^1] ^= 0xFF;
        _download.Respond(HttpStatusCode.OK, tampered);

        var result = await Installer().PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.ChecksumMismatch, result.Error);
        Assert.Null(result.Prepared);
        Assert.False(Directory.Exists(Path.Combine(_appDir, ".update")));
    }

    [Fact]
    public async Task Without_a_checksum_nothing_is_downloaded()
    {
        Release((ZipName, NewZip, false));

        var result = await Installer().PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.ChecksumMismatch, result.Error);
        Assert.Empty(_download.Requests);
    }

    [Fact]
    public async Task No_package_for_this_architecture()
    {
        Release((ZipName, NewZip, true));

        var result = await Installer(architecture: Architecture.Arm64).PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.NoPackage, result.Error);
        Assert.Empty(_download.Requests);
    }

    [Fact]
    public async Task GitHub_not_reachable()
    {
        _api.Throw(new HttpRequestException("offline"));

        var result = await Installer().PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.DownloadFailed, result.Error);
    }

    [Fact]
    public async Task A_broken_download_fails_cleanly()
    {
        Release((ZipName, NewZip, true));
        _download.Respond(HttpStatusCode.NotFound);

        var result = await Installer().PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.DownloadFailed, result.Error);
        Assert.False(Directory.Exists(Path.Combine(_appDir, ".update")));
    }

    [Fact]
    public async Task A_zip_that_is_not_this_app_is_rejected()
    {
        var other = FakePackage.Zip(new Dictionary<string, string> { ["Something.exe"] = "x" });
        Release((ZipName, other, true));
        _download.Respond(HttpStatusCode.OK, other);

        var result = await Installer().PrepareAsync(V200, cancellationToken: Ct);

        Assert.Equal(UpdateInstallError.InvalidPackage, result.Error);
        Assert.False(Directory.Exists(Path.Combine(_appDir, ".update")));
    }

    [Fact]
    public async Task Msix_is_downloaded_to_the_temp_folder()
    {
        byte[] msix = [1, 2, 3, 4];
        Release((ZipName, NewZip, true), (MsixName, msix, true));
        _download.Respond(HttpStatusCode.OK, msix);

        var result = await Installer(UpdatePackageKind.Msix).PrepareAsync(V200, cancellationToken: Ct);

        var prepared = Assert.IsType<PreparedUpdate>(result.Prepared);
        Assert.Equal(UpdatePackageKind.Msix, prepared.Kind);
        Assert.Equal(_temp.Combine("tmp", MsixName), prepared.FilePath);
        Assert.Equal(msix, File.ReadAllBytes(prepared.FilePath));
        Assert.False(Directory.Exists(Path.Combine(_appDir, ".update")));
    }

    [Fact]
    public async Task Clean_up_removes_the_downloaded_msix()
    {
        byte[] msix = [1, 2, 3, 4];
        Release((MsixName, msix, true));
        _download.Respond(HttpStatusCode.OK, msix);
        var installer = Installer(UpdatePackageKind.Msix);
        await installer.PrepareAsync(V200, cancellationToken: Ct);
        Assert.True(installer.HasLeftovers);

        Assert.True(installer.CleanUp());

        Assert.False(installer.HasLeftovers);
        Assert.False(Directory.Exists(_temp.Combine("tmp")));
    }

    [Fact]
    public async Task Clean_up_removes_the_portable_update_folders()
    {
        Release((ZipName, NewZip, true));
        _download.Respond(HttpStatusCode.OK, NewZip);
        var installer = Installer();
        await installer.PrepareAsync(V200, cancellationToken: Ct);
        Assert.True(installer.HasLeftovers);

        Assert.True(installer.CleanUp());

        Assert.False(Directory.Exists(Path.Combine(_appDir, ".update")));
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(_appDir, FakePackage.ExeName)));
    }

    /// <summary>Reports at once (Progress&lt;T&gt; would post to the thread pool).</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}

public class UpdateHelperTests
{
    [Fact]
    public void Arguments_round_trip()
    {
        var request = new UpdateHelper.Request(4242, Path.GetFullPath(Path.Combine(Path.GetTempPath(), "My Apps", "WBM")), FakePackage.ExeName);

        var args = UpdateHelper.BuildArguments(request);

        Assert.Equal(UpdateHelper.ApplyArgument, args[0]);
        Assert.Equal(request, UpdateHelper.ParseArguments(args));
    }

    [Theory]
    [InlineData("--apply-update", "--app-dir", "/abs", "--exe", "a.exe")] // no pid
    [InlineData("--apply-update", "--pid", "1", "--app-dir", "relative", "--exe", "a.exe")]
    [InlineData("--apply-update", "--pid", "1", "--app-dir", "/abs", "--exe", "../b/a.exe")]
    [InlineData("--apply-update", "--pid", "1", "--app-dir", "/abs", "--exe", "a.dll")]
    [InlineData("--apply-update", "--pid", "-1", "--app-dir", "/abs", "--exe", "a.exe")]
    [InlineData("--updated")]
    public void Rejects_incomplete_or_odd_arguments(params string[] args) =>
        Assert.Null(UpdateHelper.ParseArguments(args));

    [Fact]
    public void A_normal_start_is_no_helper_run()
    {
        Assert.False(UpdateHelper.TryRun(["app.exe"], out _));
        Assert.False(UpdateHelper.TryRun(["app.exe", UpdateHelper.UpdatedArgument], out _));
    }

    [Fact]
    public void A_helper_start_with_bad_arguments_changes_nothing_and_says_so()
    {
        Assert.True(UpdateHelper.TryRun(["app.exe", UpdateHelper.ApplyArgument, "--pid", "x"], out int exitCode));
        Assert.Equal(HelperExitCode.InvalidArguments, (HelperExitCode)exitCode);
        Assert.Equal(2, exitCode); // the numbers are kept stable across versions
    }
}
