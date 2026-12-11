using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

/// <summary>A temporary folder per test, and helpers for fake release packages.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() =>
        Path = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wbm-tests-" + Guid.NewGuid().ToString("N"))).FullName;

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    /// <summary>Writes <paramref name="files"/> (relative path → text) under <paramref name="dir"/>.</summary>
    public static void WriteFiles(string dir, IReadOnlyDictionary<string, string> files)
    {
        foreach (var (name, text) in files)
        {
            string path = System.IO.Path.Combine(dir, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal static class FakePackage
{
    public const string ExeName = "Wireless Battery Monitor Widget.exe";

    /// <summary>A ZIP with <paramref name="files"/> (relative path → text), like the release ZIP.</summary>
    public static byte[] Zip(IReadOnlyDictionary<string, string> files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
                writer.Write(text);
            }
        }
        return stream.ToArray();
    }

    public static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// <summary>A /releases/tags/… answer with one asset per name.</summary>
    public static string ReleaseJson(string tag, params (string Name, byte[] Data, bool WithDigest)[] assets)
    {
        var items = assets.Select(a =>
            $$"""
            {"name":"{{a.Name}}","size":{{a.Data.Length}},{{(a.WithDigest ? $"\"digest\":\"sha256:{Sha256(a.Data)}\"," : "")}}
             "browser_download_url":"https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/download/{{tag}}/{{a.Name}}"}
            """);
        return $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"assets":[{{string.Join(",", items)}}]}""";
    }
}
