using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>
/// The Windows sounds "Device connect" / "Device disconnect" (Settings › Sound › sound scheme), played
/// asynchronously. A sound the user set to "(none)" stays silent.
/// </summary>
internal static class SystemSounds
{
    private const uint SND_ASYNC = 0x0001;
    private const uint SND_NODEFAULT = 0x0002;
    private const uint SND_ALIAS = 0x00010000;

    public static void DeviceConnected() => Play("DeviceConnect");

    public static void DeviceDisconnected() => Play("DeviceDisconnect");

    private static void Play(string alias)
    {
        if (!PlaySound(alias, 0, SND_ALIAS | SND_ASYNC | SND_NODEFAULT))
            AppLog.Warn("Sound", $"'{alias}' could not be played");
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(string sound, nint module, uint flags);
}
