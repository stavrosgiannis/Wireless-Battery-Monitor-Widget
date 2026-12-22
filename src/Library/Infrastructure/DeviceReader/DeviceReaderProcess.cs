using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

/// <summary>A running helper program: one command line in, one reply line out.</summary>
internal interface IDeviceReaderProcess : IDisposable
{
    /// <exception cref="IOException">It has ended.</exception>
    Task<string> AskAsync(string command, CancellationToken token);
}

/// <summary>
/// The helper program as a hidden child process. It ends by itself when its input closes, so it is gone even after
/// a crash of the app.
/// </summary>
internal sealed class DeviceReaderProcess : IDeviceReaderProcess
{
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromMilliseconds(500);

    private readonly Process _process;

    private DeviceReaderProcess(Process process) => _process = process;

    /// <exception cref="IOException">It could not be started.</exception>
    public static IDeviceReaderProcess Start(string path)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            WorkingDirectory = Path.GetDirectoryName(path),
        };
        try
        {
            return new DeviceReaderProcess(Process.Start(start) ?? throw new IOException("No process was started."));
        }
        catch (Win32Exception ex)
        {
            throw new IOException($"{Path.GetFileName(path)} could not be started: {ex.Message}", ex);
        }
    }

    public async Task<string> AskAsync(string command, CancellationToken token)
    {
        await _process.StandardInput.WriteLineAsync(command.AsMemory(), token).ConfigureAwait(false);
        await _process.StandardInput.FlushAsync(token).ConfigureAwait(false);
        return await _process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false)
            ?? throw new IOException("The device reader has ended.");
    }

    /// <summary>Returns only when the process is gone: its file may have to be replaced right after.</summary>
    public void Dispose()
    {
        try
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(ExitTimeout))
            {
                _process.Kill(); // in the middle of a read
                _process.WaitForExit(ExitTimeout);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Win32Exception)
        {
            // It ended on its own.
        }
        _process.Dispose();
    }
}
