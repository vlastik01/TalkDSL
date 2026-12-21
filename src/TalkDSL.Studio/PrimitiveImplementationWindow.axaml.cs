using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

public partial class PrimitiveImplementationWindow : Window
{
    public sealed record SiteItem(PrimitiveImplementationSite Site, string Display);

    private PrimitiveImplementationReport? _report;

    /// <summary>XAML / designer constructor.</summary>
    public PrimitiveImplementationWindow()
    {
        InitializeComponent();
    }

    public PrimitiveImplementationWindow(PrimitiveImplementationReport report, string? title = null, string? subtitle = null) : this()
    {
        _report = report;
        Title = title ?? $"implementation of #{report.PrimitiveName}";
        SubtitleText.Text = subtitle ?? (report.CatalogMethods.Count == 0
            ? $"#{report.PrimitiveName} — no catalog methods"
            : $"#{report.PrimitiveName} is declared by {report.CatalogMethods.Count} catalog method{(report.CatalogMethods.Count == 1 ? "" : "s")}");

        var items = report.Sites
            .Select(s => new SiteItem(s, $"{s.Host}  {s.RelativePath}:{s.Line}"))
            .ToList();
        SitesList.ItemsSource = items;
        SitesList.SelectionChanged += (_, _) => ShowSelectedSite();
        OpenSourceButton.Click += OnOpenSourceClick;

        if (items.Count > 0)
        {
            SitesList.SelectedIndex = 0;
            ShowSelectedSite();
        }
        else
        {
            SourceEditor.Text = PrimitiveImplementationBrowser.FormatReport(report);
            OpenSourceButton.IsEnabled = false;
        }
    }

    private void ShowSelectedSite()
    {
        if (SitesList.SelectedItem is not SiteItem item || _report is null)
            return;

        var header =
            $"// {item.Site.Host} — {item.Site.RelativePath}:{item.Site.Line}\n" +
            $"// matched: {item.Site.Needle}\n\n";
        SourceEditor.Text = header + item.Site.Snippet;
        OpenSourceButton.IsEnabled = File.Exists(item.Site.AbsolutePath);
    }

    private void OnOpenSourceClick(object? sender, RoutedEventArgs e)
    {
        if (SitesList.SelectedItem is not SiteItem item || !File.Exists(item.Site.AbsolutePath))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = item.Site.AbsolutePath,
                UseShellExecute = true
            });
        }
        catch
        {
            HintText.Text = $"Could not open {item.Site.AbsolutePath}";
        }
    }
}
