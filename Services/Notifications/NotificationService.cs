using System.Diagnostics;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Wireless_Battery_Monitor_Widget.Services.Notifications;

/// <summary>
/// Windows notifications (toasts) through the Windows App SDK. Registered once at start; a click on a
/// notification raises <see cref="Invoked"/> in the running app (or starts it, see the COM activator in
/// Package.appxmanifest). Without package identity or with notifications blocked nothing is shown.
/// </summary>
public sealed class NotificationService : IDisposable
{
    private bool _isRegistered;

    /// <summary>Raised (on a background thread) when the user clicks one of our notifications.</summary>
    public event EventHandler? Invoked;

    /// <summary>Registration worked; showing can still be blocked in Windows Settings.</summary>
    public bool IsAvailable => _isRegistered;

    public void Register()
    {
        if (_isRegistered) return;
        try
        {
            AppNotificationManager.Default.NotificationInvoked += OnInvoked;
            AppNotificationManager.Default.Register();
            _isRegistered = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Notifications] Registration failed: {ex.Message}");
            AppNotificationManager.Default.NotificationInvoked -= OnInvoked;
        }
    }

    /// <summary>Shows a notification with a title and one line of text. Returns false if it could not be shown.</summary>
    public bool Show(string title, string text)
    {
        if (!_isRegistered) return false;
        try
        {
            var notification = new AppNotificationBuilder()
                .AddText(title)
                .AddText(text)
                .BuildNotification();
            AppNotificationManager.Default.Show(notification);
            return notification.Id != 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Notifications] Show failed: {ex.Message}");
            return false;
        }
    }

    private void OnInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) =>
        Invoked?.Invoke(this, EventArgs.Empty);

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
