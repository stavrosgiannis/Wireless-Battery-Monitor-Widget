using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>Why an update could not be prepared; the user is then pointed to the release page.</summary>
public enum UpdateInstallError
{
    /// <summary>GitHub could not be reached, or the download broke off.</summary>
    DownloadFailed,

    /// <summary>The release has no download for this app (architecture, ZIP or MSIX).</summary>
    NoPackage,

    /// <summary>The download does not match the SHA-256 GitHub lists for it (or GitHub lists none).</summary>
    ChecksumMismatch,

    /// <summary>The portable app sits in a folder the user cannot write to.</summary>
    FolderNotWritable,

    /// <summary>The ZIP could not be unpacked or is not this app.</summary>
    InvalidPackage,
}

/// <summary>What is ready to run: the helper of the portable update, or the .msix for App Installer.</summary>
public sealed record PreparedUpdate(UpdatePackageKind Kind, ReleaseVersion Version, string FilePath);

/// <param name="Prepared">Set when everything is downloaded and checked.</param>
public sealed record UpdatePrepareResult(PreparedUpdate? Prepared, UpdateInstallError? Error = null);

/// <summary>
/// Downloads the new release's package for this app and checks it against the SHA-256 GitHub computed
/// when it was uploaded; nothing unverified is ever unpacked or started. The portable ZIP is unpacked
/// next to the app (<see cref="PortableUpdate.Stage"/>); the .msix goes to the temp folder. Starting it
/// is left to the app (it has to quit for the portable update).
/// </summary>
public sealed class UpdateInstaller
{
    private const int BufferSize = 81920;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    private readonly UpdateChecker _checker;
    private readonly HttpClient _download;
    private readonly UpdatePackageKind _kind;
    private readonly string _appDir;
    private readonly string _exeName;
    private readonly Architecture _architecture;
    private readonly string _tempDir;

    /// <param name="download">A client for the download itself, without the API headers and with a long timeout.</param>
    /// <param name="appDir">The running app's folder (the portable app's files are replaced there).</param>
    /// <param name="exeName">The running exe's file name.</param>
    /// <param name="tempDir">Where the .msix is saved; default the user's temp folder.</param>
    public UpdateInstaller(UpdateChecker checker, HttpClient download, UpdatePackageKind kind, string appDir, string exeName,
        Architecture architecture, string? tempDir = null)
    {
        _checker = checker;
        _download = download;
        _kind = kind;
        _appDir = appDir;
        _exeName = exeName;
        _architecture = architecture;
        _tempDir = tempDir ?? Path.Combine(Path.GetTempPath(), "WirelessBatteryMonitor-update");
    }

    public UpdatePackageKind Kind => _kind;

    /// <summary>The portable app's update folders (null for MSIX).</summary>
    public PortableUpdate? Portable => _kind == UpdatePackageKind.Portable ? new PortableUpdate(_appDir) : null;

    /// <summary>Headers and timeout for the download client (GitHub wants a User-Agent).</summary>
    public static void ConfigureDownloadClient(HttpClient client, string appVersion)
    {
        client.Timeout = TimeSpan.FromMinutes(15);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WirelessBatteryMonitor", UpdateChecker.Sanitize(appVersion)));
    }

    /// <param name="progress">0…1 while downloading.</param>
    public async Task<UpdatePrepareResult> PrepareAsync(ReleaseVersion version, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var release = await _checker.GetReleaseAsync(version, cancellationToken).ConfigureAwait(false);
        if (release is null) return Fail(UpdateInstallError.DownloadFailed);
        if (release.FindPackage(_kind, _architecture) is not { } asset) return Fail(UpdateInstallError.NoPackage);
        // Without GitHub's checksum the download cannot be verified: don't install it.
        if (asset.Sha256 is null) return Fail(UpdateInstallError.ChecksumMismatch);

        return _kind == UpdatePackageKind.Portable
            ? await PreparePortableAsync(release.Version, asset, progress, cancellationToken).ConfigureAwait(false)
            : await PrepareMsixAsync(release.Version, asset, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UpdatePrepareResult> PreparePortableAsync(ReleaseVersion version, ReleaseAsset asset,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var update = new PortableUpdate(_appDir);
        if (!update.PrepareWorkDir()) return Fail(UpdateInstallError.FolderNotWritable);

        var error = await DownloadAsync(asset, update.PackagePath, progress, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            update.CleanUp();
            return Fail(error.Value);
        }

        try
        {
            update.Stage(update.PackagePath, _exeName);
            File.Delete(update.PackagePath);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Updates] Unpacking failed: {ex.Message}");
            update.CleanUp();
            return Fail(ex is UnauthorizedAccessException ? UpdateInstallError.FolderNotWritable : UpdateInstallError.InvalidPackage);
        }
        return new(new PreparedUpdate(UpdatePackageKind.Portable, version, Path.Combine(update.StagedAppDir, _exeName)));
    }

    private async Task<UpdatePrepareResult> PrepareMsixAsync(ReleaseVersion version, ReleaseAsset asset,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
            Directory.CreateDirectory(_tempDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Updates] Temp folder: {ex.Message}");
            return Fail(UpdateInstallError.DownloadFailed);
        }

        string path = Path.Combine(_tempDir, asset.Name);
        var error = await DownloadAsync(asset, path, progress, cancellationToken).ConfigureAwait(false);
        return error is null
            ? new(new PreparedUpdate(UpdatePackageKind.Msix, version, path))
            : Fail(error.Value);
    }

    /// <summary>Downloads to <paramref name="path"/> and checks size and SHA-256; a bad file is deleted.</summary>
    private async Task<UpdateInstallError?> DownloadAsync(ReleaseAsset asset, string path, IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _download.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Debug.WriteLine($"[Updates] Download answered {(int)response.StatusCode}");
                return UpdateInstallError.DownloadFailed;
            }

            long total = asset.Size > 0 ? asset.Size : response.Content.Headers.ContentLength ?? -1;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long written = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                var buffer = new byte[BufferSize];
                int read;
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                while (true)
                {
                    // A connection that stops delivering would otherwise hang forever (the client's timeout
                    // ends with the headers): give up after a while without any data.
                    stall.CancelAfter(StallTimeout);
                    try
                    {
                        read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new IOException($"No data for {StallTimeout.TotalSeconds:0} s.");
                    }
                    if (read == 0) break;
                    sha.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    written += read;
                    if (total > 0) progress?.Report(Math.Min(1.0, (double)written / total));
                }
            }

            string actual = Convert.ToHexStringLower(sha.GetHashAndReset());
            if ((asset.Size > 0 && written != asset.Size) || actual != asset.Sha256)
            {
                Debug.WriteLine($"[Updates] {asset.Name}: {written} bytes, SHA-256 {actual}; expected {asset.Size}, {asset.Sha256}");
                TryDelete(path);
                return UpdateInstallError.ChecksumMismatch;
            }
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException
                                       && !cancellationToken.IsCancellationRequested)
        {
            Debug.WriteLine($"[Updates] Download failed: {ex.Message}");
            TryDelete(path);
            return ex is UnauthorizedAccessException ? UpdateInstallError.FolderNotWritable : UpdateInstallError.DownloadFailed;
        }
    }

    /// <summary>Files of an earlier update are still there (see <see cref="CleanUp"/>).</summary>
    public bool HasLeftovers => Portable?.HasLeftovers ?? Directory.Exists(_tempDir);

    /// <summary>
    /// Deletes what an update left behind: the portable app's <c>.update</c> and <c>.update-backup</c>, or the
    /// downloaded .msix (App Installer is done with it once the new version runs). False: try again later.
    /// </summary>
    public bool CleanUp()
    {
        if (Portable is { } portable) return !portable.HasLeftovers || portable.CleanUp();
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Updates] Clean-up of {_tempDir} failed: {ex.Message}");
            return false;
        }
    }

    private static UpdatePrepareResult Fail(UpdateInstallError error) => new(null, error);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
