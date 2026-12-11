using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public sealed class PortableUpdateTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _appDir;
    private readonly PortableUpdate _update;

    private static readonly Dictionary<string, string> OldFiles = new()
    {
        [FakePackage.ExeName] = "old exe",
        ["App.dll"] = "old dll",
        ["Assets/AppIcon.ico"] = "old icon",
        ["Assets/Removed.png"] = "only in the old version",
        ["README.txt"] = "old readme",
    };

    private static readonly Dictionary<string, string> NewFiles = new()
    {
        [FakePackage.ExeName] = "new exe",
        ["App.dll"] = "new dll",
        ["Assets/AppIcon.ico"] = "new icon",
        ["New.dll"] = "only in the new version",
        ["README.txt"] = "new readme",
    };

    public PortableUpdateTests()
    {
        _appDir = _temp.Combine("WirelessBatteryMonitor");
        TempFolder.WriteFiles(_appDir, OldFiles);
        // Something of the user's in the same folder: never touched.
        File.WriteAllText(Path.Combine(_appDir, "my-notes.txt"), "mine");
        _update = new PortableUpdate(_appDir, sleep: _ => { });
    }

    public void Dispose() => _temp.Dispose();

    private string Read(string relative) => File.ReadAllText(Path.Combine(_appDir, relative));

    private void StageNewVersion()
    {
        Assert.True(_update.PrepareWorkDir());
        File.WriteAllBytes(_update.PackagePath, FakePackage.Zip(NewFiles));
        _update.Stage(_update.PackagePath, FakePackage.ExeName);
    }

    [Fact]
    public void Stages_the_new_version_inside_the_app_folder()
    {
        StageNewVersion();

        Assert.Equal("new exe", File.ReadAllText(Path.Combine(_update.StagedAppDir, FakePackage.ExeName)));
        Assert.StartsWith(_appDir, _update.StagedAppDir);
        Assert.Equal("old exe", Read(FakePackage.ExeName));
    }

    [Fact]
    public void Apply_replaces_the_app_files_and_keeps_everything_else()
    {
        StageNewVersion();

        _update.Apply();

        Assert.Equal("new exe", Read(FakePackage.ExeName));
        Assert.Equal("new dll", Read("App.dll"));
        Assert.Equal("new icon", Read("Assets/AppIcon.ico"));
        Assert.Equal("only in the new version", Read("New.dll"));
        Assert.Equal("mine", Read("my-notes.txt"));
        // The whole old Assets folder was swapped: a file only the old version had is gone with it.
        Assert.False(File.Exists(Path.Combine(_appDir, "Assets", "Removed.png")));
        Assert.Equal("old exe", File.ReadAllText(Path.Combine(_update.BackupDir, FakePackage.ExeName)));
    }

    [Fact]
    public void RollBack_restores_the_old_version()
    {
        StageNewVersion();
        _update.Apply();

        _update.RollBack();

        foreach (var (name, text) in OldFiles) Assert.Equal(text, Read(name));
        Assert.False(File.Exists(Path.Combine(_appDir, "New.dll")));
        Assert.Equal("mine", Read("my-notes.txt"));
    }

    [Fact]
    public void A_failed_apply_leaves_the_old_version_in_place()
    {
        StageNewVersion();
        int copied = 0;
        var failing = new PortableUpdate(_appDir, sleep: _ => { })
        {
            // The third file fails (disk full, …): the old files have all been moved away by then.
            CopyFile = (from, to) =>
            {
                if (++copied == 3) throw new IOException("disk full");
                File.Copy(from, to);
            },
        };

        Assert.Throws<IOException>(failing.Apply);

        foreach (var (name, text) in OldFiles) Assert.Equal(text, Read(name));
        Assert.False(File.Exists(Path.Combine(_appDir, "New.dll")));
        Assert.Equal("mine", Read("my-notes.txt"));
    }

    [Fact]
    public void Stage_rejects_a_package_without_the_exe()
    {
        Assert.True(_update.PrepareWorkDir());
        File.WriteAllBytes(_update.PackagePath, FakePackage.Zip(new Dictionary<string, string> { ["Other.exe"] = "x" }));

        Assert.Throws<InvalidDataException>(() => _update.Stage(_update.PackagePath, FakePackage.ExeName));
    }

    [Fact]
    public void Stage_rejects_a_package_that_writes_outside_its_folder()
    {
        Assert.True(_update.PrepareWorkDir());
        File.WriteAllBytes(_update.PackagePath, FakePackage.Zip(new Dictionary<string, string>
        {
            [FakePackage.ExeName] = "x",
            ["../../evil.txt"] = "x",
        }));

        Assert.ThrowsAny<IOException>(() => _update.Stage(_update.PackagePath, FakePackage.ExeName));
        Assert.False(File.Exists(_temp.Combine("evil.txt")));
    }

    [Fact]
    public void Started_marker_and_clean_up()
    {
        StageNewVersion();
        _update.Apply();
        Assert.False(_update.HasStarted);

        _update.MarkStarted();
        Assert.True(_update.HasStarted);

        Assert.True(_update.HasLeftovers);
        Assert.True(_update.CleanUp());
        Assert.False(_update.HasLeftovers);
        Assert.Equal("new exe", Read(FakePackage.ExeName));
    }
}
