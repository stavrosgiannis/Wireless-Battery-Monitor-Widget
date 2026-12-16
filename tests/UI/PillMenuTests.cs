using Wireless_Battery_Monitor_Widget.Services.Updates;
using Wireless_Battery_Monitor_Widget.UI;

namespace Wireless_Battery_Monitor_Widget.Tests.UI;

public class PillMenuTests
{
    /// <summary>Stands in for Strings.Get: the key in brackets ("{0}" kept for the version), so the test sees which string was used.</summary>
    private static string Text(string key) => key.StartsWith("MenuUpdate", StringComparison.Ordinal) ? $"<{key} {{0}}>" : $"<{key}>";

    private static readonly ReleaseVersion Update = new(1, 4, 2);

    private static List<PillMenuCommand?> Commands(IReadOnlyList<PillMenuItem> items) => [.. items.Select(i => i.Command)];

    [Fact]
    public void Without_an_update_it_has_everything_the_tray_menu_had()
    {
        var items = PillMenu.Build(new PillMenuState(StartWithWindows: false), Text);

        Assert.Equal(
            [PillMenuCommand.OpenWindow, PillMenuCommand.RefreshNow, PillMenuCommand.ToggleAutostart,
                PillMenuCommand.ResetPosition, null, PillMenuCommand.Quit],
            Commands(items));
        Assert.Equal(["<MenuOpenWindow>", "<RefreshNow>", "<MenuStartWithWindows>", "<MenuResetPosition>", null, "<MenuQuit>"],
            items.Select(i => i.Text));
    }

    [Fact]
    public void Open_window_is_the_default_entry_and_the_only_one()
    {
        var items = PillMenu.Build(new PillMenuState(StartWithWindows: true, Update, CanInstall: true), Text);

        Assert.Equal(PillMenuCommand.OpenWindow, Assert.Single(items, i => i.IsDefault).Command);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Autostart_entry_shows_the_current_state(bool startWithWindows)
    {
        var items = PillMenu.Build(new PillMenuState(startWithWindows), Text);

        Assert.Equal(startWithWindows, items.Single(i => i.Command == PillMenuCommand.ToggleAutostart).IsChecked);
        Assert.Equal(startWithWindows ? 1 : 0, items.Count(i => i.IsChecked)); // nothing else has a check mark
    }

    [Fact]
    public void Quit_comes_last_after_a_separator()
    {
        var items = PillMenu.Build(new PillMenuState(false, Update), Text);

        Assert.Equal(PillMenuCommand.Quit, items[^1].Command);
        Assert.True(items[^2].IsSeparator);
        Assert.Null(items[^2].Command);
    }

    [Fact]
    public void Installable_update_gets_an_install_entry_with_its_version()
    {
        var items = PillMenu.Build(new PillMenuState(false, Update, CanInstall: true), Text);

        var entry = Assert.Single(items, i => i.Command == PillMenuCommand.InstallUpdate);
        Assert.Equal("<MenuUpdateInstall 1.4.2>", entry.Text);
        Assert.DoesNotContain(items, i => i.Command == PillMenuCommand.OpenReleasePage);
    }

    [Fact]
    public void Update_this_build_cannot_install_opens_its_release_page()
    {
        var items = PillMenu.Build(new PillMenuState(false, Update, CanInstall: false), Text);

        var entry = Assert.Single(items, i => i.Command == PillMenuCommand.OpenReleasePage);
        Assert.Equal("<MenuUpdateAvailable 1.4.2>", entry.Text);
    }

    [Fact]
    public void Update_being_installed_is_shown_grayed_out()
    {
        var items = PillMenu.Build(new PillMenuState(false, Update, CanInstall: true, IsInstalling: true), Text);

        var entry = Assert.Single(items, i => i.Text == "<MenuUpdateInstalling 1.4.2>");
        Assert.Null(entry.Command);
        Assert.DoesNotContain(items, i => i.Command is PillMenuCommand.InstallUpdate or PillMenuCommand.OpenReleasePage);
    }

    [Fact]
    public void Update_entry_sits_before_the_separator()
    {
        var items = PillMenu.Build(new PillMenuState(false, Update, CanInstall: true), Text);

        int update = items.ToList().FindIndex(i => i.Command == PillMenuCommand.InstallUpdate);
        Assert.Equal(items.Count - 3, update);
    }

    [Fact]
    public void Separator_is_the_only_entry_without_text()
    {
        Assert.True(PillMenuItem.Separator.IsSeparator);
        Assert.All(PillMenu.Build(new PillMenuState(true, Update), Text).Where(i => !i.IsSeparator),
            i => Assert.False(string.IsNullOrEmpty(i.Text)));
    }

    [Fact]
    public void Every_string_it_uses_exists_in_both_languages()
    {
        var keys = new List<string>();
        string Record(string key)
        {
            keys.Add(key);
            return key + " {0}";
        }
        PillMenu.Build(new PillMenuState(false, Update, CanInstall: true), Record);
        PillMenu.Build(new PillMenuState(false, Update, CanInstall: false), Record);
        PillMenu.Build(new PillMenuState(false, Update, IsInstalling: true), Record);

        Assert.Contains("MenuQuit", keys); // the check below is not vacuous
        foreach (string language in new[] { "de-DE", "en-US" })
        {
            string resources = File.ReadAllText(ResourcesFile(language));
            Assert.All(keys.Distinct(), key => Assert.Contains($"<data name=\"{key}\"", resources));
        }
    }

    private static string ResourcesFile(string language)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Strings", language, "Resources.resw")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, "src", "Strings", language, "Resources.resw");
    }
}
