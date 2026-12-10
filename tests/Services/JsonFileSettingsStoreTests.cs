using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public sealed class JsonFileSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wbm-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Missing_file_is_an_empty_store()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        Assert.False(store.TryGet<string>("any", out _));
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Values_survive_a_restart_and_the_folder_is_created()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        store.Set("Text", "hello");
        store.Set("Flag", true);
        store.Set("Number", 42);
        store.Set("Offset", 120.5);

        var reloaded = new JsonFileSettingsStore(SettingsPath);
        Assert.True(reloaded.TryGet<string>("Text", out var text));
        Assert.Equal("hello", text);
        Assert.True(reloaded.TryGet<bool>("Flag", out var flag));
        Assert.True(flag);
        Assert.True(reloaded.TryGet<int>("Number", out var number));
        Assert.Equal(42, number);
        Assert.True(reloaded.TryGet<double>("Offset", out var offset));
        Assert.Equal(120.5, offset);
    }

    [Fact]
    public void Numbers_read_back_as_the_type_asked_for()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        store.Set("Whole", 120.0);
        store.Set("Fraction", 1.5);

        var reloaded = new JsonFileSettingsStore(SettingsPath);
        Assert.True(reloaded.TryGet<int>("Whole", out var whole));
        Assert.Equal(120, whole);
        Assert.True(reloaded.TryGet<double>("Whole", out var asDouble));
        Assert.Equal(120.0, asDouble);
        Assert.False(reloaded.TryGet<int>("Fraction", out _));
    }

    [Fact]
    public void Value_of_another_type_reads_as_absent()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        store.Set("Text", "30");
        Assert.False(store.TryGet<int>("Text", out _));

        var reloaded = new JsonFileSettingsStore(SettingsPath);
        Assert.False(reloaded.TryGet<int>("Text", out _));
        Assert.False(reloaded.TryGet<bool>("Text", out _));
        Assert.True(reloaded.TryGet<object>("Text", out _)); // what ResetToDefaults relies on
    }

    [Fact]
    public void Remove_persists()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        store.Set("A", 1);
        store.Set("B", 2);
        store.Remove("A");

        var reloaded = new JsonFileSettingsStore(SettingsPath);
        Assert.False(reloaded.TryGet<int>("A", out _));
        Assert.True(reloaded.TryGet<int>("B", out _));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("")]
    public void Unreadable_file_is_kept_as_bad_and_defaults_are_used(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);

        var store = new JsonFileSettingsStore(SettingsPath);

        Assert.False(store.TryGet<object>("anything", out _));
        Assert.True(File.Exists(SettingsPath + ".bad"));
        Assert.Equal(content, File.ReadAllText(SettingsPath + ".bad"));
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void File_with_a_BOM_is_read()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{\"Notifications.LowBatteryThreshold\": 30}", new System.Text.UTF8Encoding(true));

        var store = new JsonFileSettingsStore(SettingsPath);

        Assert.True(store.TryGet<int>("Notifications.LowBatteryThreshold", out var value));
        Assert.Equal(30, value);
    }

    [Fact]
    public void No_temp_file_is_left_behind()
    {
        var store = new JsonFileSettingsStore(SettingsPath);
        store.Set("A", 1);
        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!).Select(Path.GetFileName));
    }
}
