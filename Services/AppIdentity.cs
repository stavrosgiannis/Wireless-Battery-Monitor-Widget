using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Services;

/// <summary>
/// Whether the app runs with package identity (installed MSIX, or the dev registration of
/// <c>dotnet run</c> / Visual Studio) or unpackaged (the portable ZIP). Settings, autostart and
/// notifications pick their implementation from this (see App's composition root).
/// </summary>
internal static partial class AppIdentity
{
    private const int AppModelErrorNoPackage = 15700;

    /// <summary>True when the process has package identity.</summary>
    public static bool IsPackaged { get; } = HasPackageIdentity();

    private static bool HasPackageIdentity()
    {
        // Asking for the length only: ERROR_INSUFFICIENT_BUFFER with identity, APPMODEL_ERROR_NO_PACKAGE without.
        uint length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) != AppModelErrorNoPackage;
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);
}
