using System.Security.Cryptography;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Downloads a file of one of this repository's releases and checks it against the SHA-256 GitHub computed when it
/// was uploaded. Nothing else the app downloads is ever unpacked or started.
/// </summary>
internal static class VerifiedDownload
{
    private const int BufferSize = 81920;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Downloads to <paramref name="path"/> and checks size and SHA-256; a bad file is deleted.</summary>
    /// <param name="progress">0…1 while downloading.</param>
    /// <returns>Null when the file is there and correct.</returns>
    public static async Task<UpdateInstallError?> SaveAsync(HttpClient download, ReleaseAsset asset, string path,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        // Without GitHub's checksum the download cannot be verified.
        if (asset.Sha256 is null) return UpdateInstallError.ChecksumMismatch;
        try
        {
            using var response = await download.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                UpdateLog.Fail($"Download answered {(int)response.StatusCode}");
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
                UpdateLog.Fail($"{asset.Name}: {written} bytes, SHA-256 {actual}; expected {asset.Size}, {asset.Sha256}");
                TryDelete(path);
                return UpdateInstallError.ChecksumMismatch;
            }
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException
                                       && !cancellationToken.IsCancellationRequested)
        {
            UpdateLog.Fail($"Download failed: {ex.Message}");
            TryDelete(path);
            return ex is UnauthorizedAccessException ? UpdateInstallError.FolderNotWritable : UpdateInstallError.DownloadFailed;
        }
    }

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
