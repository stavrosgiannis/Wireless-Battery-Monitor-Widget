using System.Runtime.InteropServices;
using System.Text.Json;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>One download of a release, as GitHub's API lists it under "assets".</summary>
/// <param name="Sha256">The SHA-256 GitHub computed on upload ("digest": "sha256:…"), lower-case hex.</param>
public sealed record ReleaseAsset(string Name, Uri Url, long Size, string? Sha256);

/// <summary>A published release: its version and downloads.</summary>
public sealed record ReleaseInfo(ReleaseVersion Version, IReadOnlyList<ReleaseAsset> Assets)
{
    /// <summary>Where every release download of this repository lives (GitHub redirects from there to its storage).</summary>
    public const string DownloadUrlPrefix =
        "https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/download/";

    /// <summary>
    /// The release JSON of /releases/latest or /releases/tags/…; null for anything unexpected (no JSON, a
    /// draft or pre-release, a tag that is not v1.2.3). Assets with a missing or foreign URL are left out.
    /// </summary>
    public static ReleaseInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (IsTrue(root, "draft") || IsTrue(root, "prerelease")) return null;
            if (!root.TryGetProperty("tag_name", out var tagName) || tagName.ValueKind != JsonValueKind.String) return null;
            if (!ReleaseVersion.TryParse(tagName.GetString(), out var version) || version.IsUnknown) return null;

            return new ReleaseInfo(version, ParseAssets(root));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The download for this app: "WirelessBatteryMonitor-1.2.3-win-x64.zip" for the portable app,
    /// ".msix" for the installed package. Null when the release has none for this architecture.
    /// </summary>
    public ReleaseAsset? FindPackage(UpdatePackageKind kind, Architecture architecture)
    {
        if (ArchitectureName(architecture) is not { } arch) return null;
        string extension = kind == UpdatePackageKind.Msix ? "msix" : "zip";
        string name = $"WirelessBatteryMonitor-{Version}-win-{arch}.{extension}";
        return Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The architecture as the names of the downloads have it; null for one that is not built.</summary>
    internal static string? ArchitectureName(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "x64",
        Architecture.Arm64 => "arm64",
        _ => null,
    };

    /// <summary>The downloads of a release's JSON object.</summary>
    internal static List<ReleaseAsset> ParseAssets(JsonElement release)
    {
        List<ReleaseAsset> assets = [];
        if (release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
                if (ParseAsset(item) is { } asset) assets.Add(asset);
        }
        return assets;
    }

    private static ReleaseAsset? ParseAsset(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (!TryGetString(item, "name", out var name) || !TryGetString(item, "browser_download_url", out var url)) return null;
        // Only downloads of this repository's releases (the URL comes from api.github.com over HTTPS anyway).
        if (!url.StartsWith(DownloadUrlPrefix, StringComparison.Ordinal) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        long size = item.TryGetProperty("size", out var sizeValue) && sizeValue.TryGetInt64(out var s) ? s : -1;
        string? sha = null;
        if (TryGetString(item, "digest", out var digest) && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            string hex = digest["sha256:".Length..].ToLowerInvariant();
            if (hex.Length == 64 && hex.All(char.IsAsciiHexDigit)) sha = hex;
        }
        return new ReleaseAsset(name, uri, size, sha);
    }

    private static bool TryGetString(JsonElement obj, string name, out string value)
    {
        value = "";
        if (!obj.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString() ?? "";
        return value.Length > 0;
    }

    private static bool IsTrue(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}

/// <summary>How the running app was installed, and so which download replaces it.</summary>
public enum UpdatePackageKind
{
    /// <summary>The portable ZIP: the files next to the exe are replaced.</summary>
    Portable,

    /// <summary>The installed MSIX: the new package is handed to Windows' App Installer.</summary>
    Msix,
}
