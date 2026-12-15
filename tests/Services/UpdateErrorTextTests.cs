using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class UpdateErrorTextTests
{
    [Theory]
    [InlineData(UpdateInstallError.DownloadFailed, "UpdateErrorDownload")]
    [InlineData(UpdateInstallError.NoPackage, "UpdateErrorNoPackage")]
    [InlineData(UpdateInstallError.ChecksumMismatch, "UpdateErrorChecksum")]
    [InlineData(UpdateInstallError.FolderNotWritable, "UpdateErrorFolder")]
    [InlineData(UpdateInstallError.InvalidPackage, "UpdateErrorPackage")]
    public void Each_error_has_its_own_text(UpdateInstallError error, string key)
    {
        Assert.Equal(key, UpdateErrorText.ResourceKey(error));
    }

    [Fact]
    public void Every_key_exists_in_both_languages()
    {
        foreach (var error in Enum.GetValues<UpdateInstallError>())
        {
            string key = UpdateErrorText.ResourceKey(error);
            foreach (string language in new[] { "de-DE", "en-US" })
                Assert.Contains($"<data name=\"{key}\"", File.ReadAllText(ResourcesFile(language)));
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
