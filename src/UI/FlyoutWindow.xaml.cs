using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI.Views;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>The tabs of <see cref="FlyoutWindow"/>.</summary>
    public enum FlyoutTab
    {
        Devices,
        General,
        Appearance,
    }

    /// <summary>
    /// The app window, in the style of the Windows 11 tray flyouts: borderless, acrylic, rounded, with a
    /// header (app name, connected devices, refresh, quit, close) and the tabs <c>TabDevices</c>, <c>TabGeneral</c> and <c>TabAppearance</c>.
    /// Opened from a click on the pill it sits above the pill, on the pill's monitor; otherwise (the pill's
    /// context menu, a second start of the app, a notification) bottom-right above the notification area. It always opens on <c>TabDevices</c> and closes on Esc, on the close button or
    /// when it loses focus. Its height follows the page up to <see cref="MaxHeight"/>; longer pages scroll.
    /// The window is created once and only hidden, so reopening is instant.
    /// </summary>
    public sealed partial class FlyoutWindow : Window
    {
        private const double FlyoutWidth = 420;        // DIPs
        private const double MaxHeight = 620;          // DIPs, less when the work area is smaller
        private const double ScreenMargin = 12;        // DIPs to the taskbar and the screen edge
        // A click on the pill first takes focus from the flyout (hiding it) and only then reports the
        // click. A toggle request this soon after hiding is that same click and must not reopen it.
        private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(500);

        private readonly nint _hwnd;
        private readonly BatteryMonitor _monitor;
        private readonly AppSettings _settings;
        private DateTime _hiddenAt = DateTime.MinValue;
        private RectInt32? _anchor; // the pill it was opened from; null: above the notification area
        private RectInt32 _lastBounds;
        private bool _isOpen;
        private bool _isClosed;

        public FlyoutWindow(BatteryMonitor monitor, GeneralViewServices general, AppearanceViewServices appearance)
        {
            InitializeComponent();
            _monitor = monitor;
            _settings = general.Settings;
            GeneralPage.Initialize(general);
            AppearancePage.Initialize(appearance);
            _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

            var presenter = OverlappedPresenter.Create();
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            AppWindow.SetPresenter(presenter);
            AppWindow.IsShownInSwitchers = false;
            Native.MakeFlyoutWindow(_hwnd);

            string appName = Strings.Get("AppDisplayName");
            Title = appName;
            AppNameText.Text = appName;
            SetButtonText(RefreshButton, Strings.Get("RefreshNow"));
            SetButtonText(QuitButton, Strings.Get("MenuQuit"));
            SetButtonText(CloseButton, Strings.Get("Close"));

            // Also when a control inside (e.g. the expander) already handled the key.
            Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Root_KeyDown), handledEventsToo: true);
            // The page got taller or shorter (expander, tab switch, devices): follow it.
            PageHost.SizeChanged += (_, _) => { if (_isOpen) Place(); };
            DevicesPage.CompatibilityRequested += (_, _) => ShowCompatibility();

            Activated += OnActivated;
            _monitor.DevicesChanged += OnDevicesChanged;
            _settings.Changed += OnSettingChanged;
            Closed += (_, _) =>
            {
                _isClosed = true;
                _monitor.DevicesChanged -= OnDevicesChanged;
                _settings.Changed -= OnSettingChanged;
            };
        }

        public bool IsOpen => _isOpen;

        /// <summary>The quit button ("Beenden") was clicked; the app ends.</summary>
        public event EventHandler? QuitRequested;

        /// <summary>Opens the window, or closes it when it is open (pill click).</summary>
        /// <param name="anchor">Screen bounds of the clicked pill; null opens it above the notification area.</param>
        public void Toggle(RectInt32? anchor = null)
        {
            if (_isOpen) Hide();
            else if (DateTime.Now - _hiddenAt > ReopenGuard) Show(anchor);
        }

        /// <param name="anchor">Screen bounds of the clicked pill; null opens it above the notification area.</param>
        public void Show(RectInt32? anchor = null)
        {
            _anchor = anchor;
            Native.RestoreIfMinimized(_hwnd);
            SystemTheme.Apply(Root, _settings.Theme);
            ShowTab(FlyoutTab.Devices);
            Render(_monitor.Devices);
            Place();
            _isOpen = true; // from here on, page size changes during the first layout re-place it

            AppWindow.Show(true);
            Activate();
            Native.SetForegroundWindow(_hwnd);
            // Focus inside the window so Esc reaches Root; programmatic focus draws no focus rect.
            RefreshButton.Focus(FocusState.Programmatic);
        }

        public void Hide()
        {
            if (!_isOpen) return;
            _isOpen = false;
            _hiddenAt = DateTime.Now;
            AppWindow.Hide();
        }

        /// <summary>Selects a tab and shows its page (scrolled to the top).</summary>
        public void ShowTab(FlyoutTab tab)
        {
            var item = tab switch
            {
                FlyoutTab.General => GeneralTab,
                FlyoutTab.Appearance => AppearanceTab,
                _ => DevicesTab,
            };
            if (Tabs.SelectedItem != item) Tabs.SelectedItem = item; // raises SelectionChanged
            else ShowPage(tab);
        }

        /// <summary><c>TabGeneral</c>, scrolled to <c>SectionCompatibility</c> once the page is laid out.</summary>
        public void ShowCompatibility()
        {
            ShowTab(FlyoutTab.General);
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, GeneralPage.BringCompatibilityIntoView);
        }

        private void Tabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
            ShowPage(sender.SelectedItem == GeneralTab ? FlyoutTab.General
                : sender.SelectedItem == AppearanceTab ? FlyoutTab.Appearance
                : FlyoutTab.Devices);

        private void ShowPage(FlyoutTab tab)
        {
            DevicesPage.Visibility = tab == FlyoutTab.Devices ? Visibility.Visible : Visibility.Collapsed;
            GeneralPage.Visibility = tab == FlyoutTab.General ? Visibility.Visible : Visibility.Collapsed;
            AppearancePage.Visibility = tab == FlyoutTab.Appearance ? Visibility.Visible : Visibility.Collapsed;
            if (tab == FlyoutTab.General) GeneralPage.Refresh(); // e.g. monitors connected meanwhile
            if (tab == FlyoutTab.Appearance) AppearancePage.Refresh();
            PageScroller.ChangeView(null, 0, null, disableAnimation: true);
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

        /// <summary>
        /// The theme applies at once; threshold, battery colors and orientation change the cards' icons.
        /// </summary>
        private void OnSettingChanged(object? sender, SettingChangedEventArgs e)
        {
            if (_isClosed || !_isOpen) return;
            if (e.Key == AppSettings.Keys.Theme) SystemTheme.Apply(Root, _settings.Theme);
            else if (AppSettings.Keys.BatteryLook.Contains(e.Key)) Render(_monitor.Devices);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

        private void QuitButton_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);

        private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_isClosed || !_isOpen) return; // rendered fresh on the next Show
                Render(devices);
            });

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshButton.IsEnabled = false;
            DevicesPage.ShowRefreshing();
            try
            {
                await _monitor.RefreshNowAsync();
            }
            catch (Exception ex)
            {
                AppLog.Error("Flyout", $"Refresh failed: {ex}");
            }
            finally
            {
                RefreshButton.IsEnabled = true;
                RefreshButton.Focus(FocusState.Programmatic);
            }
            if (_isClosed) return;
            Render(_monitor.Devices);
        }

        private void Render(IReadOnlyList<WirelessDevice> devices)
        {
            SubtitleText.Text = devices.Count switch
            {
                0 => Strings.Get("HeaderDevicesNone"),
                1 => Strings.Get("HeaderDevicesOne"),
                int n => Strings.Format("HeaderDevicesMany", n),
            };
            DevicesPage.Render(devices, _monitor.LastUpdated, _settings.BatteryLook);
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

            // Rows of Root are Auto, Auto, *: measured without a height limit, * takes the whole page.
            Root.Measure(new Size(FlyoutWidth, double.PositiveInfinity));
            double maxDips = Math.Min(MaxHeight, work.Height / scale - 2 * ScreenMargin);
            double heightDips = Math.Min(Root.DesiredSize.Height, maxDips);

            int width = (int)Math.Ceiling(FlyoutWidth * scale);
            int height = (int)Math.Ceiling(heightDips * scale);
            int margin = (int)Math.Round(ScreenMargin * scale);
            int maxLeft = work.Right - width - margin;
            int left = _anchor is { } pill
                ? Math.Max(work.Left + margin, Math.Min(pill.X + (pill.Width - width) / 2, maxLeft))
                : maxLeft;
            // A taskbar at the top (pill above the work area) opens the window below it.
            int top = _anchor is { } p && p.Y < work.Top ? work.Top + margin : work.Bottom - height - margin;
            var bounds = new RectInt32(left, top, width, height);
            if (bounds.Equals(_lastBounds) && _isOpen) return;
            _lastBounds = bounds;
            AppWindow.MoveAndResize(bounds);
        }

        private static void SetButtonText(Button button, string text)
        {
            ToolTipService.SetToolTip(button, text);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, text);
        }
    }
}
