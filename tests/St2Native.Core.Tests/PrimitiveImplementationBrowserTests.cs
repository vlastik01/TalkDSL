using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class PrimitiveImplementationBrowserTests
{
    private const string RefreshViewAdd = """
        RefreshView >> add: childView [
            <protocol: 'children'>
            "Install scrollable content (usually a ScrollView)."
            <primitive: #widgetAddChild>
            ^ self
        ]
        """;

    [Fact]
    public void ResolvePrimitiveName_reads_widgetAddChild_from_the_refresh_view_method()
    {
        var caret = RefreshViewAdd.IndexOf("widgetAddChild", StringComparison.Ordinal) + 3;
        Assert.Equal("widgetAddChild", PrimitiveImplementationBrowser.ResolvePrimitiveName(RefreshViewAdd, null, caret));
        Assert.Equal("widgetAddChild", PrimitiveImplementationBrowser.ResolvePrimitiveName(RefreshViewAdd, "#widgetAddChild", 0));
        Assert.Equal("widgetAddChild", PrimitiveImplementationBrowser.ResolvePrimitiveName(RefreshViewAdd, "widgetAddChild", 0));
    }

    [Fact]
    public void ResolvePrimitiveName_does_not_treat_the_smalltalk_selector_add_as_a_primitive()
    {
        var caret = RefreshViewAdd.IndexOf("add:", StringComparison.Ordinal) + 1;
        Assert.Null(PrimitiveImplementationBrowser.ResolvePrimitiveName(RefreshViewAdd, null, caret));
        Assert.Null(PrimitiveImplementationBrowser.ResolvePrimitiveName(RefreshViewAdd, "add:", 0));
    }

    [Fact]
    public void Find_widgetAddChild_shows_host_add_implementations_not_the_catalog_tag()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(repo));

        var report = PrimitiveImplementationBrowser.Find(repo, "widgetAddChild");
        Assert.True(report.SourceRootFound);
        Assert.Contains(report.CatalogMethods, m => m == "RefreshView>>add:");

        Assert.Contains(report.Sites, s =>
            s.Host == "Live"
            && s.RelativePath.EndsWith("SmalltalkInterpreter.cs", StringComparison.Ordinal)
            && s.Snippet.Contains("widget.Children.Add(child)", StringComparison.Ordinal));

        Assert.Contains(report.Sites, s =>
            s.Host == "C#"
            && s.Snippet.Contains("w.Children.Add(c)", StringComparison.Ordinal));

        Assert.Contains(report.Sites, s =>
            s.Host == "Kotlin"
            && s.Snippet.Contains("target.children.add(child)", StringComparison.Ordinal));

        Assert.Contains(report.Sites, s =>
            s.Host == "Swift"
            && s.Snippet.Contains("w.children.append(c)", StringComparison.Ordinal));

        Assert.DoesNotContain(report.Sites, s =>
            s.RelativePath.Contains("BuiltInClassCatalog.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Sites, s =>
            s.Snippet.Contains("<primitive: #widgetAddChild>", StringComparison.Ordinal));
    }

    private const string RaisedButtonNativePress = """
        RaisedButton >> nativePress: aBoolean [
            <protocol: 'styling'>
            "true: platform press."
            <primitive: #widgetProp>
            ^ self
        ]
        """;

    [Fact]
    public void ResolveWidgetPropertyName_reads_the_property_from_the_method_or_a_sender()
    {
        var inTag = RaisedButtonNativePress.IndexOf("widgetProp", StringComparison.Ordinal) + 2;
        Assert.Equal("nativePress", PrimitiveImplementationBrowser.ResolveWidgetPropertyName(RaisedButtonNativePress, null, inTag));
        var inHeader = RaisedButtonNativePress.IndexOf("nativePress:", StringComparison.Ordinal) + 3;
        Assert.Equal("nativePress", PrimitiveImplementationBrowser.ResolveWidgetPropertyName(RaisedButtonNativePress, null, inHeader));

        const string sender = "foo [ ^ RaisedButton new nativePress: true; yourself ]";
        var onSend = sender.IndexOf("nativePress:", StringComparison.Ordinal) + 3;
        Assert.Equal("nativePress", PrimitiveImplementationBrowser.ResolveWidgetPropertyName(sender, null, onSend));

        var add = RefreshViewAdd.IndexOf("add:", StringComparison.Ordinal) + 1;
        Assert.Null(PrimitiveImplementationBrowser.ResolveWidgetPropertyName(RefreshViewAdd, null, add));
    }

    [Fact]
    public void FindWidgetPropertyUsages_lists_host_reads_of_nativePress()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(repo));

        var report = PrimitiveImplementationBrowser.FindWidgetPropertyUsages(repo, "nativePress:");
        Assert.Equal("nativePress", report.PrimitiveName);
        Assert.Contains("RaisedButton>>nativePress:", report.CatalogMethods);
        Assert.Contains(report.Sites, s => s.Host == "Live" && s.RelativePath.EndsWith("MainWindow.axaml.cs", StringComparison.Ordinal));
        Assert.Contains(report.Sites, s => s.Host == "C#" && s.RelativePath.EndsWith("CSharpDesktopEmitter.cs", StringComparison.Ordinal));
        Assert.Contains(report.Sites, s => s.Host == "Kotlin");
        Assert.DoesNotContain(report.Sites, s => s.RelativePath.Contains("BuiltInClassCatalog.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Find_httpGetBytes_follows_the_selector_because_hosts_omit_the_primitive_symbol()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(repo));

        var report = PrimitiveImplementationBrowser.Find(repo, "#httpGetBytes");
        Assert.Contains(report.CatalogMethods, m => m == "Http class>>getBytes:");
        Assert.Contains(report.Sites, s =>
            s.Host == "Live"
            && (s.Snippet.Contains("HttpGetBytes", StringComparison.Ordinal)
                || s.Snippet.Contains("getBytes:", StringComparison.Ordinal)));
        Assert.DoesNotContain(
            "httpGetBytes",
            File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Interpreter", "SmalltalkInterpreter.cs")));
    }
}
