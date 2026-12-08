using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>What the "Aussehen" tab works with.</summary>
/// <param name="PreviewEffect">Plays the connect effect on the pill ("Vorschau").</param>
public sealed record AppearanceViewServices(AppSettings Settings, Action PreviewEffect);

/// <summary>
/// The "Aussehen" tab: Erscheinungsbild (theme, widget style, visible elements, layout, battery
/// orientation, background opacity) and Symbole und Animationen (icon size, connect effect and sound,
/// battery colors). Every control writes its setting at once; the pill and the window follow
/// <see cref="AppSettings.Changed"/> live, and so do the controls when settings change elsewhere (reset).
/// </summary>
public sealed partial class AppearanceView : UserControl
{
    private static readonly TimeSpan ColorWriteDelay = TimeSpan.FromMilliseconds(150);
    private static readonly Color DarkText = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
    private static readonly Color LightText = Color.FromArgb(0xE4, 0x00, 0x00, 0x00);

    private AppearanceViewServices? _services;
    private Dictionary<ComboBox, (Func<int> Get, Action<int> Set)> _choices = [];
    private readonly Dictionary<string, (Border Swatch, ColorPicker Picker)> _colors = [];
    private DispatcherQueueTimer? _colorTimer;
    private (string Level, Color Color)? _pendingColor;
    private bool _isLoading; // controls are being set from the settings: no write-back

    public AppearanceView()
    {
        InitializeComponent();
    }

    private AppSettings Settings => _services!.Settings;

    public void Initialize(AppearanceViewServices services)
    {
        _services = services;
        var s = services.Settings;
        // Item order in the XAML = enum order, except where noted.
        _choices = new()
        {
            [ThemeCombo] = (() => (int)s.Theme, i => s.Theme = (AppTheme)i),
            [PillStyleCombo] = (() => (int)s.PillStyle, i => s.PillStyle = (PillStyle)i),
            [PillContentCombo] = (() => (int)s.PillContent, i => s.PillContent = (PillContent)i),
            [PillLayoutCombo] = (() => (int)s.PillLayout, i => s.PillLayout = (PillLayout)i),
            [OrientationCombo] = (() => (int)s.BatteryOrientation, i => s.BatteryOrientation = (BatteryOrientation)i),
            [EffectCombo] = (() => (int)s.ConnectionEffect, i => s.ConnectionEffect = (ConnectionEffect)i),
        };
        foreach (var (level, button, swatch) in new[]
        {
            ("High", ColorHighButton, ColorHighSwatch),
            ("Medium", ColorMediumButton, ColorMediumSwatch),
            ("Low", ColorLowButton, ColorLowSwatch),
        })
        {
            _colors[level] = (swatch, AttachColorPicker(level, button));
        }
        FooterText.Text = Strings.Format("GeneralFooter", DeviceReportBuilder.AppVersion);
        s.Changed += (_, _) => DispatcherQueue.TryEnqueue(Refresh);
        ActualThemeChanged += (_, _) => Refresh(); // the default "high" color is the theme's text color
        Refresh();
    }

    /// <summary>Re-reads every setting into the controls.</summary>
    public void Refresh()
    {
        if (_services is null) return;
        _isLoading = true;
        try
        {
            foreach (var (combo, binding) in _choices) combo.SelectedIndex = binding.Get();
            PreviewEffectButton.IsEnabled = Settings.ConnectionEffect != ConnectionEffect.None;
            OpacitySlider.Value = Settings.BackgroundOpacity;
            OpacityText.Text = $"{Settings.BackgroundOpacity} %";
            IconSizeAutoToggle.IsOn = Settings.IconSizeAuto;
            IconScaleSlider.Value = Settings.IconScale;
            IconScaleSlider.IsEnabled = !Settings.IconSizeAuto;
            IconScaleText.Text = Settings.IconSizeAuto ? "100 %" : $"{Settings.IconScale} %";
            IconScaleText.Opacity = Settings.IconSizeAuto ? 0.5 : 1;
            SoundToggle.IsOn = Settings.ConnectionSound;
            RefreshColors();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void Choice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || sender is not ComboBox { SelectedIndex: >= 0 } combo || !_choices.TryGetValue(combo, out var binding)) return;
        binding.Set(combo.SelectedIndex);
    }

    private void OpacitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.BackgroundOpacity = (int)Math.Round(e.NewValue);
        OpacityText.Text = $"{Settings.BackgroundOpacity} %";
    }

    private void IconSizeAutoToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.IconSizeAuto = IconSizeAutoToggle.IsOn;
    }

    private void IconScaleSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.IconScale = (int)Math.Round(e.NewValue);
        IconScaleText.Text = $"{Settings.IconScale} %";
    }

    private void SoundToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.ConnectionSound = SoundToggle.IsOn;
        if (SoundToggle.IsOn) Interop.SystemSounds.DeviceConnected(); // what it will sound like
    }

    private void PreviewEffectButton_Click(object sender, RoutedEventArgs e) => _services?.PreviewEffect();

    private void ResetColorsButton_Click(object sender, RoutedEventArgs e)
    {
        _pendingColor = null;
        _colorTimer?.Stop();
        Settings.ResetBatteryColors();
    }

    // ---- Battery colors ----

    /// <summary>A flyout with a color picker on the button; picking writes the color shortly after the last change.</summary>
    private ColorPicker AttachColorPicker(string level, Button button)
    {
        var picker = new ColorPicker
        {
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
        };
        picker.ColorChanged += (_, args) =>
        {
            if (_isLoading) return;
            _pendingColor = (level, args.NewColor);
            _colorTimer ??= CreateColorTimer();
            _colorTimer.Stop();
            _colorTimer.Start();
        };
        button.Flyout = new Flyout { Content = picker };
        ToolTipService.SetToolTip(button, Strings.Get("ColorPickTooltip"));
        return picker;
    }

    private DispatcherQueueTimer CreateColorTimer()
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = ColorWriteDelay;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => WritePendingColor();
        return timer;
    }

    private void WritePendingColor()
    {
        if (_pendingColor is not { } pending || _services is null) return;
        _pendingColor = null;
        var (level, color) = pending;
        switch (level)
        {
            case "High": Settings.BatteryColorHigh = color; break;
            case "Medium": Settings.BatteryColorMedium = color; break;
            default: Settings.BatteryColorLow = color; break;
        }
    }

    /// <summary>Swatches and pickers show the chosen colors, or the defaults of the current theme.</summary>
    private void RefreshColors()
    {
        var look = Settings.BatteryLook.Palette;
        var themeText = ActualTheme == ElementTheme.Light ? LightText : DarkText;
        ShowColor("High", look.High ?? themeText);
        ShowColor("Medium", look.Medium ?? BatteryPalette.DefaultMedium);
        ShowColor("Low", look.Low ?? BatteryPalette.DefaultLow);
        ResetColorsButton.IsEnabled = look != BatteryPalette.Default;
    }

    private void ShowColor(string level, Color color)
    {
        if (!_colors.TryGetValue(level, out var parts)) return;
        parts.Swatch.Background = new SolidColorBrush(color);
        if (_pendingColor is null && parts.Picker.Color != color) parts.Picker.Color = color;
    }
}
