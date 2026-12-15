namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Which UI string explains a failed "Jetzt installieren" (the notification and the settings panel show the
/// same text). Only the resource key, so it stays free of WinUI and testable; callers look it up with
/// <c>Strings.Get</c>.
/// </summary>
public static class UpdateErrorText
{
    public static string ResourceKey(UpdateInstallError error) => error switch
    {
        UpdateInstallError.NoPackage => "UpdateErrorNoPackage",
        UpdateInstallError.ChecksumMismatch => "UpdateErrorChecksum",
        UpdateInstallError.FolderNotWritable => "UpdateErrorFolder",
        UpdateInstallError.InvalidPackage => "UpdateErrorPackage",
        _ => "UpdateErrorDownload",
    };
}
