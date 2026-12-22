// Updates version 1 with its own code: UpdateChecker, UpdateInstaller and UpdateHelper of the released
// sources. Only GitHub is replaced, by the files of a release folder on this PC.
//
//   OldUpdater portable <release folder> <version> <folder of the portable app>
//   OldUpdater msix     <release folder> <version>       prints the path of the downloaded package
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Services.Updates;

const string ExeName = "Wireless Battery Monitor Widget.exe";
var kind = args[0] == "msix" ? UpdatePackageKind.Msix : UpdatePackageKind.Portable;
string appDir = kind == UpdatePackageKind.Portable ? args[3] : AppContext.BaseDirectory;

var github = new GitHubFolder(args[1], args[2]);
var checker = new UpdateChecker(new HttpClient(github));
var installer = new UpdateInstaller(checker, new HttpClient(github), kind, appDir, ExeName, Architecture.X64);

var check = await checker.CheckAsync(new ReleaseVersion(1, 2, 5));
Console.Error.WriteLine($"1.2.5 checks for updates: {check.Status} {check.Latest}");
if (check is not { Status: UpdateCheckStatus.UpdateAvailable, Latest: { } latest }) return 1;

var result = await installer.PrepareAsync(latest);
Console.Error.WriteLine($"1.2.5 downloads and checks the package: {result.Error?.ToString() ?? "ok"}");
if (result.Prepared is not { } prepared) return 1;

if (kind == UpdatePackageKind.Msix)
{
    // Version 1 now opens this file in Windows' App Installer.
    Console.WriteLine(prepared.FilePath);
    return 0;
}

// As in UpdateCoordinator.StartPreparedUpdate: start the helper, then quit.
var info = new ProcessStartInfo(prepared.FilePath) { UseShellExecute = false, WorkingDirectory = installer.Portable!.StagedAppDir };
foreach (string argument in UpdateHelper.BuildArguments(new UpdateHelper.Request(Environment.ProcessId, installer.Portable.AppDir, ExeName)))
    info.ArgumentList.Add(argument);
using var helper = Process.Start(info)!;
Console.Error.WriteLine($"1.2.5 started the new version's helper (process {helper.Id}) and quits.");
return 0;

/// <summary>api.github.com and github.com for one release, whose downloads are the files of a folder.</summary>
sealed class GitHubFolder(string folder, string version) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string url = request.RequestUri!.AbsoluteUri;
        HttpContent? content =
            url == UpdateChecker.LatestReleaseApiUrl || url == UpdateChecker.ReleaseApiUrl(Parse(version)).AbsoluteUri ? new StringContent(ReleaseJson())
            : url.StartsWith(ReleaseInfo.DownloadUrlPrefix + $"v{version}/", StringComparison.Ordinal) ? new ByteArrayContent(File.ReadAllBytes(Path.Combine(folder, Path.GetFileName(url))))
            : null;
        return Task.FromResult(new HttpResponseMessage(content is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = content });
    }

    private static ReleaseVersion Parse(string text) =>
        ReleaseVersion.TryParse(text, out var version) ? version : throw new ArgumentException($"Not a version: {text}");

    private string ReleaseJson() => JsonSerializer.Serialize(new
    {
        tag_name = $"v{version}",
        draft = false,
        prerelease = false,
        assets = Directory.GetFiles(folder).Select(file => new
        {
            name = Path.GetFileName(file),
            browser_download_url = ReleaseInfo.DownloadUrlPrefix + $"v{version}/" + Path.GetFileName(file),
            size = new FileInfo(file).Length,
            digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))),
        }),
    });
}
