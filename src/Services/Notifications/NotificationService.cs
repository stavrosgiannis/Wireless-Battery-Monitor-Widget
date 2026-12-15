using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Wireless_Battery_Monitor_Widget.UI;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Notifications;

/// <summary>
/// Windows notifications (toasts) through the Windows App SDK. Registered once at start; a click on a
/// notification raises <see cref="Invoked"/> in the running app (or starts it, see the COM activator in
/// Package.appxmanifest). Unpackaged (portable), the Windows App SDK registers the activator itself
/// (under HKCU, pointing to the running exe) with the name and icon given here. With notifications
/// blocked nothing is shown.
/// </summary>
public sealed class NotificationService : IDisposable
{
    private bool _isRegistered;

    /// <summary>Raised (on a background thread) when the user clicks one of our notifications.</summary>
    public event EventHandler? Invoked;

    /// <summary>Raised (on a background thread) for a button made with an action (<see cref="ShowWithAction"/>).</summary>
    public event EventHandler<string>? ActionInvoked;

    private const string ActionKey = "action";

    /// <summary>Registration worked; showing can still be blocked in Windows Settings.</summary>
    public bool IsAvailable => _isRegistered;

    public void Register()
    {
        if (_isRegistered) return;
        try
        {
            AppNotificationManager.Default.NotificationInvoked += OnInvoked;
            if (AppIdentity.IsPackaged) AppNotificationManager.Default.Register();
            else AppNotificationManager.Default.Register(Strings.Get("AppDisplayName"), UnpackagedIconUri());
            _isRegistered = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Notifications", $"Registration failed: {ex.Message}");
            AppNotificationManager.Default.NotificationInvoked -= OnInvoked;
        }
    }

    /// <summary>Shows a notification with a title and one line of text. Returns false if it could not be shown.</summary>
    public bool Show(string title, string text) => Show(title, text, button: null);

    /// <summary>
    /// Like <see cref="Show(string, string)"/>, with a button that opens <paramref name="button"/>'s link
    /// in the browser (Windows opens it; the app is not involved). A click elsewhere raises <see cref="Invoked"/>.
    /// </summary>
    public bool Show(string title, string text, (string Label, Uri Link)? button)
    {
        if (!_isRegistered) return false;
        try
        {
            var builder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(text);
            if (button is { } b) builder.AddButton(new AppNotificationButton(b.Label).SetInvokeUri(b.Link));
            var notification = builder.BuildNotification();
            AppNotificationManager.Default.Show(notification);
            return notification.Id != 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Notifications", $"Show failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// A notification with a button that raises <see cref="ActionInvoked"/> with <paramref name="action"/>
    /// in the app, and optionally a second one that opens a link in the browser.
    /// </summary>
    public bool ShowWithAction(string title, string text, (string Label, string Action) button, (string Label, Uri Link)? link = null)
    {
        if (!_isRegistered) return false;
        try
        {
            var builder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(text)
                .AddButton(new AppNotificationButton(button.Label).AddArgument(ActionKey, button.Action));
            if (link is { } l) builder.AddButton(new AppNotificationButton(l.Label).SetInvokeUri(l.Link));
            var notification = builder.BuildNotification();
            AppNotificationManager.Default.Show(notification);
            return notification.Id != 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Notifications", $"Show failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>The icon shown in the notification's header (the manifest's logo when packaged).</summary>
    private static Uri UnpackagedIconUri() =>
        new(Path.Combine(AppContext.BaseDirectory, "Assets", "Square44x44Logo.scale-200.png"));

    private void OnInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        if (args.Arguments.TryGetValue(ActionKey, out var action) && !string.IsNullOrEmpty(action))
            ActionInvoked?.Invoke(this, action);
        else
            Invoked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Stops listening. The registration itself stays: a packaged app keeps its notification activator,
    /// so a click on a notification in the notification center still starts the app after it exited.
    /// </summary>
    public void Dispose()
    {
        if (!_isRegistered) return;
        _isRegistered = false;
        AppNotificationManager.Default.NotificationInvoked -= OnInvoked;
    }
}
