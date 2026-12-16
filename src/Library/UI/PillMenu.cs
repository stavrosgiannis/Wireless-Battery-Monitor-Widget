using System.Globalization;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>What an entry of the pill's context menu does; the app maps each to its action.</summary>
internal enum PillMenuCommand
{
    OpenWindow,
    RefreshNow,
    ToggleAutostart,
    ResetPosition,
    InstallUpdate,
    OpenReleasePage,
    Quit,
}

/// <summary>
/// One entry of the pill's context menu. A null <see cref="Text"/> is a separator; a null
/// <see cref="Command"/> is shown grayed out (e.g. "Update wird installiert …").
/// </summary>
internal sealed record PillMenuItem(string? Text, PillMenuCommand? Command = null, bool IsChecked = false, bool IsDefault = false)
{
    public static PillMenuItem Separator { get; } = new(Text: null);

    public bool IsSeparator => Text is null;
}

/// <summary>What the menu shows depends on: the autostart switch and the update state, read when it opens.</summary>
/// <param name="StartWithWindows">"Mit Windows starten" is on (checked).</param>
/// <param name="AvailableUpdate">A newer release, if the update check found one.</param>
/// <param name="CanInstall">This build can install it itself (else the entry opens its release page).</param>
/// <param name="IsInstalling">It is being installed right now.</param>
internal readonly record struct PillMenuState(
    bool StartWithWindows, ReleaseVersion? AvailableUpdate = null, bool CanInstall = false, bool IsInstalling = false);

/// <summary>
/// The context menu of the taskbar pill (right click), which replaced the tray icon's menu: open the app
/// window, refresh, autostart, reset the position, the update when there is one, and quit. Built anew each
/// time it opens. The strings come in through <c>text</c> (<c>Strings.Get</c> in the app), so this stays
/// free of WinUI and testable.
/// </summary>
internal static class PillMenu
{
    /// <param name="text">Looks up a UI string by its resource key.</param>
    public static IReadOnlyList<PillMenuItem> Build(PillMenuState state, Func<string, string> text)
    {
        List<PillMenuItem> items =
        [
            new(text("MenuOpenWindow"), PillMenuCommand.OpenWindow, IsDefault: true),
            new(text("RefreshNow"), PillMenuCommand.RefreshNow),
            new(text("MenuStartWithWindows"), PillMenuCommand.ToggleAutostart, IsChecked: state.StartWithWindows),
            new(text("MenuResetPosition"), PillMenuCommand.ResetPosition),
        ];
        if (state.AvailableUpdate is { } update)
        {
            if (state.IsInstalling)
                items.Add(new(Format(text("MenuUpdateInstalling"), update)));
            else if (state.CanInstall)
                items.Add(new(Format(text("MenuUpdateInstall"), update), PillMenuCommand.InstallUpdate));
            else
                items.Add(new(Format(text("MenuUpdateAvailable"), update), PillMenuCommand.OpenReleasePage));
        }
        items.Add(PillMenuItem.Separator);
        items.Add(new(text("MenuQuit"), PillMenuCommand.Quit));
        return items;
    }

    private static string Format(string format, ReleaseVersion version) =>
        string.Format(CultureInfo.CurrentCulture, format, version);
}
