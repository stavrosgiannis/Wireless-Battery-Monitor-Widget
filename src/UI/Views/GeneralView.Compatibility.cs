using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Wireless_Battery_Monitor_Widget.Services.Devices;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// Panel "Kompatibilität": search the supported devices, and open a prefilled GitHub issue with
/// the device report (shown beforehand in the expander, and copyable). Nothing is sent by the app itself:
/// the browser opens and the user decides whether to submit.
/// </summary>
public sealed partial class GeneralView
{
    private const int MaxResults = 5;
    private const int MaxDetailLines = 4;
    private DeviceReport? _report;

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchResults.Children.Clear();
        string query = SearchBox.Text.Trim();
        SearchResults.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (query.Length == 0) return;

        var families = DeviceSearch.Find(_services?.DeviceReader.Current?.Info.Families ?? [], query);
        foreach (var family in families.Take(MaxResults))
            SearchResults.Children.Add(ResultLine("", "SystemFillColorSuccessBrush", family.Name, family.Notes));
        if (families.Count == 0)
            SearchResults.Children.Add(ResultLine("", "TextFillColorSecondaryBrush",
                Strings.Get("CompatibilityNoMatchTitle"), Strings.Get("CompatibilityNoMatchDetail")));
    }

    private static FrameworkElement ResultLine(string glyph, string brushKey, string title, string detail)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 0, 0),
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[brushKey],
        });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        text.Children.Add(new TextBlock
        {
            Text = detail,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = MaxDetailLines,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private async void ReportExpander_Expanding(Expander sender, ExpanderExpandingEventArgs args) => await LoadReportAsync();

    private async void CreateIssueButton_Click(object sender, RoutedEventArgs e)
    {
        CreateIssueButton.IsEnabled = false;
        try
        {
            var report = await LoadReportAsync();
            if (report is null) return;
            string device = SearchBox.Text.Trim();
            string title = Strings.Get("IssueTitlePrefix") + device;
            await Windows.System.Launcher.LaunchUriAsync(IssueLink.Build(report, title, device));
        }
        catch (Exception ex)
        {
            AppLog.Error("Compatibility", $"Opening the issue failed: {ex}");
        }
        finally
        {
            CreateIssueButton.IsEnabled = true;
        }
    }

    /// <summary>Collects the report afresh (devices may have changed) and shows it in the expander.</summary>
    private async Task<DeviceReport?> LoadReportAsync()
    {
        ReportText.Text = Strings.Get("ReportCollecting");
        try
        {
            _report = await Task.Run(_services!.Reports.BuildAsync);
            ReportText.Text = _report.ToText();
            return _report;
        }
        catch (Exception ex)
        {
            AppLog.Error("Compatibility", $"Report failed: {ex}");
            ReportText.Text = Strings.Get("ReportFailed");
            return null;
        }
    }

    private void CopyReportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null) return;
        var package = new DataPackage();
        package.SetText(_report.ToText());
        Clipboard.SetContent(package);
        CopyStatus.Text = Strings.Get("ReportCopied");
    }
}
