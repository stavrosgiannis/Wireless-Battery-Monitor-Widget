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
        ["Old.dll"] = "only in the old version",
        ["Assets/AppIcon.ico"] = "old icon",
        ["Assets/Removed.png"] = "only in the old version",
        ["README.txt"] = "old readme",
        // As release.yml writes it; "Gone.dll" is listed but no longer there (deleted by hand).
        [PortableUpdate.FileListName] = string.Join("\r\n",
            "Assets", "App.dll", "Gone.dll", "Old.dll", "README.txt", PortableUpdate.FileListName, FakePackage.ExeName),
    };

    private static readonly Dictionary<string, string> NewFiles = new()
    {
        [FakePackage.ExeName] = "new exe",
        ["App.dll"] = "new dll",
        ["Assets/AppIcon.ico"] = "new icon",
        ["New.dll"] = "only in the new version",
        ["README.txt"] = "new readme",
        [PortableUpdate.FileListName] = string.Join("\r\n",
            "Assets", "App.dll", "New.dll", "README.txt", PortableUpdate.FileListName, FakePackage.ExeName),
    };

    /// <summary>The top-level names of the new version, as <see cref="PortableUpdate.Apply"/> sees them staged.</summary>
    private static IEnumerable<string> NewTopLevelNames => NewFiles.Keys.Select(k => k.Split('/')[0]).Distinct();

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
        // A top-level file only the old version had (its file list says so) goes to the backup as well.
        Assert.False(File.Exists(Path.Combine(_appDir, "Old.dll")));
        Assert.Equal("only in the old version", File.ReadAllText(Path.Combine(_update.BackupDir, "Old.dll")));
    }

    [Fact]
    public void Old_files_are_deleted_once_the_new_version_started()
    {
        StageNewVersion();
        _update.Apply();
        _update.MarkStarted();

        Assert.True(_update.CleanUp());

        Assert.False(File.Exists(Path.Combine(_appDir, "Old.dll")));
        Assert.Equal("mine", Read("my-notes.txt"));
        Assert.Equal("new exe", Read(FakePackage.ExeName));
    }

    [Fact]
    public void Without_a_file_list_the_names_of_the_releases_before_it_count()
    {
        // A 1.2.x folder: no file list, the .NET runtime next to the exe, and the user's own files.
        File.Delete(Path.Combine(_appDir, PortableUpdate.FileListName));
        TempFolder.WriteFiles(_appDir, new Dictionary<string, string>
        {
            ["coreclr.dll"] = "old runtime",
            ["de-DE/Microsoft.ui.xaml.dll.mui"] = "old resources",
            ["System.Private.CoreLib.dll"] = "old runtime",
            ["Something.dll"] = "the user's, never in a release",
        });
        StageNewVersion();

        var obsolete = _update.ObsoleteNames(NewTopLevelNames);
        _update.Apply();

        Assert.Equal(["coreclr.dll", "de-DE", "System.Private.CoreLib.dll"], obsolete);
        Assert.False(File.Exists(Path.Combine(_appDir, "coreclr.dll")));
        Assert.False(Directory.Exists(Path.Combine(_appDir, "de-DE")));
        Assert.Equal("old runtime", File.ReadAllText(Path.Combine(_update.BackupDir, "coreclr.dll")));
        // Old.dll is in no release's ZIP and this folder has no list naming it: it stays, like the user's files.
        Assert.Equal("only in the old version", Read("Old.dll"));
        Assert.Equal("the user's, never in a release", Read("Something.dll"));
        Assert.Equal("mine", Read("my-notes.txt"));
    }

    [Fact]
    public void The_file_list_names_nothing_outside_the_app_folder()
    {
        File.WriteAllText(_temp.Combine("outside.txt"), "not the app's");
        Directory.CreateDirectory(Path.Combine(_appDir, "Sub"));
        File.WriteAllText(Path.Combine(_appDir, "Sub", "inner.txt"), "x");
        File.WriteAllText(Path.Combine(_appDir, PortableUpdate.FileListName), string.Join("\n",
            "", "  ", ".", "..", "../outside.txt", "..\\outside.txt", "Sub/inner.txt", _temp.Combine("outside.txt"),
            PortableUpdate.WorkDirName, PortableUpdate.BackupDirName, " Old.dll "));
        StageNewVersion();

        Assert.Equal(["Old.dll"], _update.ObsoleteNames(NewTopLevelNames));
        _update.Apply();

        Assert.Equal("not the app's", File.ReadAllText(_temp.Combine("outside.txt")));
        Assert.Equal("x", Read("Sub/inner.txt"));
        Assert.True(Directory.Exists(_update.StagedAppDir));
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
