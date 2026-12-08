using System.Diagnostics;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Compact device list in the style of the Windows 11 tray flyouts: borderless, acrylic, rounded.
    /// Opened from the pill it sits above the pill, on the pill's monitor; from the tray icon, bottom-right
    /// above the notification area. Closes on Esc or when it loses focus.
    /// The window is created once and only hidden, so reopening is instant.
    /// </summary>
    public sealed partial class FlyoutWindow : Window
    {
        private const double FlyoutWidth = 320;        // DIPs
        private const double ScreenMargin = 12;        // DIPs to the taskbar and the screen edge
        private const double MaxHeightRatio = 0.8;     // of the work area
        // A click on the tray icon first takes focus from the flyout (hiding it) and only then reports
        // the click. A toggle request this soon after hiding is that same click and must not reopen it.
        private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(500);

        private readonly nint _hwnd;
        private readonly BatteryMonitor _monitor;
        private DateTime _hiddenAt = DateTime.MinValue;
        private RectInt32? _anchor; // the pill it was opened from; null: the tray
        private bool _isOpen;
        private bool _isClosed;

        public FlyoutWindow(BatteryMonitor monitor)
        {
            InitializeComponent();
            _monitor = monitor;
            _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

            var presenter = OverlappedPresenter.Create();
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            AppWindow.SetPresenter(presenter);
            AppWindow.IsShownInSwitchers = false;
            AppWindow.Title = "Akkustand";
            Native.MakeFlyoutWindow(_hwnd);

            Activated += OnActivated;
            _monitor.DevicesChanged += OnDevicesChanged;
            Closed += (_, _) =>
            {
                _isClosed = true;
                _monitor.DevicesChanged -= OnDevicesChanged;
            };
        }

        public bool IsOpen => _isOpen;

        /// <summary>Opens the flyout, or closes it when it is open (tray icon / pill click).</summary>
        /// <param name="anchor">Screen bounds of the clicked pill; null opens it above the tray.</param>
        public void Toggle(RectInt32? anchor = null)
        {
            if (_isOpen) Hide();
            else if (DateTime.Now - _hiddenAt > ReopenGuard) Show(anchor);
        }

        /// <param name="anchor">Screen bounds of the clicked pill; null opens it above the tray.</param>
        public void Show(RectInt32? anchor = null)
        {
            _anchor = anchor;
            Native.RestoreIfMinimized(_hwnd);
            SystemTheme.Apply(Root);
            Render(_monitor.Devices);
            Place();

            AppWindow.Show(true);
            Activate();
            Native.SetForegroundWindow(_hwnd);
            // Focus inside the window so Esc reaches Root.KeyDown; programmatic focus draws no focus rect.
            RefreshButton.Focus(FocusState.Programmatic);
            _isOpen = true;
        }

        public void Hide()
        {
            if (!_isOpen) return;
            _isOpen = false;
            _hiddenAt = DateTime.Now;
            AppWindow.Hide();
        }

        private void OnActivated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated) Hide();
        }

        private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            Hide();
        }

        private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_isClosed || !_isOpen) return; // rendered fresh on the next Show
                Render(devices);
                Place();
            });

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshButton.IsEnabled = false;
            StatusText.Text = "Aktualisiere…";
            try
            {
                await _monitor.RefreshNowAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Flyout] Refresh failed: {ex}");
            }
            finally
            {
                RefreshButton.IsEnabled = true;
                RefreshButton.Focus(FocusState.Programmatic);
            }
            if (_isClosed) return;
            Render(_monitor.Devices);
            Place();
        }

        private void Render(IReadOnlyList<WirelessDevice> devices)
        {
            DeviceList.Children.Clear();
            var styles = new FlyoutRow.Styles(
                (Style)Root.Resources["SecondaryTextStyle"], (Style)Root.Resources["ChargingIconStyle"]);
            foreach (var device in devices) DeviceList.Children.Add(FlyoutRow.Create(device, styles));

            if (devices.Count == 0)
            {
                DeviceList.Children.Add(new TextBlock
                {
                    Text = "Kein kabelloses Gerät gefunden",
                    Style = styles.Secondary,
                    Margin = new Thickness(12, 8, 12, 8),
                });
            }

            StatusText.Text = _monitor.LastUpdated is DateTime at
                ? $"Aktualisiert um {at:HH:mm} Uhr"
                : "Suche Geräte…";
        }

        /// <summary>
        /// Above the pill it was opened from (centered on it, kept inside its monitor's work area), or
        /// bottom-right of the primary taskbar's monitor; just above the taskbar, sized to the content.
        /// </summary>
        private void Place()
        {
            nint monitor = _anchor is { } a
                ? Native.MonitorFromRect(new Native.RECT { Left = a.X, Top = a.Y, Right = a.X + a.Width, Bottom = a.Y + a.Height })
                : Native.MonitorFromWindow(Native.FindWindow("Shell_TrayWnd", null) is var tray and not 0 ? tray : _hwnd);
            if (!Native.TryGetMonitorInfo(monitor, out var info)) return;
            var work = info.WorkArea;
            double scale = Native.GetDpiForMonitor(monitor) / 96.0;

            Root.Measure(new Size(FlyoutWidth, double.PositiveInfinity));
            double heightDips = Math.Min(Root.DesiredSize.Height, work.Height / scale * MaxHeightRatio);

            int width = (int)Math.Ceiling(FlyoutWidth * scale);
            int height = (int)Math.Ceiling(heightDips * scale);
            int margin = (int)Math.Round(ScreenMargin * scale);
            int maxLeft = work.Right - width - margin;
            int left = _anchor is { } pill
                ? Math.Max(work.Left + margin, Math.Min(pill.X + (pill.Width - width) / 2, maxLeft))
                : maxLeft;
            // A taskbar at the top (pill above the work area) opens the flyout below it.
            int top = _anchor is { } p && p.Y < work.Top ? work.Top + margin : work.Bottom - height - margin;
            AppWindow.MoveAndResize(new RectInt32(left, top, width, height));
        }
    }
}
