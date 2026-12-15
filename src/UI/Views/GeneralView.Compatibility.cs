using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// Panel "Kompatibilität anfragen": search the supported models, and open a prefilled GitHub issue with
/// the device report (shown beforehand in the expander, and copyable). Nothing is sent by the app itself:
/// the browser opens and the user decides whether to submit.
/// </summary>
public sealed partial class GeneralView
{
    private const int MaxModelsShown = 4;
    private DeviceReport? _report;
    /// <summary>Set by "Akku-Abfrage testen": later reports (and the issue) include the query test too.</summary>
    private bool _testQueries;

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchResults.Children.Clear();
        string query = SearchBox.Text.Trim();
        SearchResults.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (query.Length == 0) return;

        bool found = false;
        foreach (var family in DeviceCatalog.Families)
        {
            var models = family.Match(query);
            bool isBluetooth = family.Id == "bluetooth";
            if (models.Count == 0 && !(isBluetooth && family.Keywords.Any(k => query.Contains(k, StringComparison.OrdinalIgnoreCase))))
                continue;
            found = true;
            string detail = Strings.Get($"Catalog_{family.Id}_Detail");
            if (models.Count > 0)
                detail = string.Join(", ", models.Take(MaxModelsShown)) + (models.Count > MaxModelsShown ? ", …" : "") + "\n" + detail;
            SearchResults.Children.Add(ResultLine("", "SystemFillColorSuccessBrush", Strings.Get($"Catalog_{family.Id}_Title"), detail));
        }
        if (!found)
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
        ReportText.Text = Strings.Get(_testQueries ? "QueryTestRunning" : "ReportCollecting");
        try
        {
            bool testQueries = _testQueries;
            _report = await Task.Run(() => _services!.Reports.BuildAsync(testQueries));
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

    private async void QueryTestButton_Click(object sender, RoutedEventArgs e)
    {
        QueryTestButton.IsEnabled = false;
        try
        {
            _testQueries = true;
            CopyStatus.Text = Strings.Get("QueryTestRunning");
            await LoadReportAsync();
            CopyStatus.Text = "";
        }
        finally
        {
            QueryTestButton.IsEnabled = true;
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
