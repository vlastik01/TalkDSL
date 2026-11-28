using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiXamlParserPageRootTests
{
    [Theory]
    [InlineData("ContentPage", true)]
    [InlineData("BasePage", true)]
    [InlineData("WelcomePage", true)]
    [InlineData("Shell", false)]
    [InlineData("ContentView", false)]
    [InlineData("ResourceDictionary", false)]
    public void IsMigratablePageRoot_matches_toolkit_bases(string name, bool expected)
        => Assert.Equal(expected, MauiXamlParser.IsMigratablePageRoot(name));
}

public class MauiGapSuggestionBuilderTests
{
    [Fact]
    public void Effect_stub_suggests_update_branch_and_host_notes()
    {
        var stub = new MauiHoistedInteraction
        {
            Kind = "Effect",
            SourceType = "GlowRoutingEffect",
            SourceFile = "MainPage.xaml",
            Line = 42,
            ControlElement = "Entry",
            MessageSymbol = "effect_glowRoutingEffect",
            IsStubGap = true
        };

        var suggestion = MauiGapSuggestionBuilder.FromStubInteraction(stub);

        Assert.Equal(MauiGapCategory.Effect, suggestion.Category);
        Assert.Contains("#effect_glowRoutingEffect", suggestion.SuggestedSmalltalk);
        Assert.Contains("-> [", suggestion.SuggestedSmalltalk);
        Assert.Contains("TODO: implement GlowRoutingEffect", suggestion.SuggestedSmalltalk);
        Assert.Contains("focusBorderColor", suggestion.SuggestedHostNotes);
        Assert.Contains("GlowRoutingEffect", suggestion.AgentPrompt);
        Assert.False(string.IsNullOrWhiteSpace(suggestion.SuggestedInterop));
    }

    [Fact]
    public void NuGet_gap_suggests_interop_json_and_message_stub()
    {
        var diagnostic = new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            "App.csproj",
            null,
            "NuGet:CommunityToolkit.Maui",
            "External NuGet package 'CommunityToolkit.Maui' is not automatically migrated.",
            "Expose needed APIs via smallsharp.interop.json.");

        var suggestion = MauiGapSuggestionBuilder.FromDiagnostic(diagnostic);

        Assert.Equal(MauiGapCategory.NuGet, suggestion.Category);
        Assert.Contains("CommunityToolkit.Maui", suggestion.SuggestedSmalltalk);
        Assert.Contains("nativeLibraries", suggestion.SuggestedInterop);
        Assert.Contains("CommunityToolkit.Maui", suggestion.SuggestedInterop);
        Assert.Contains("smallsharp.interop.json", suggestion.SuggestedHostNotes);
        Assert.Contains("NuGet", suggestion.AgentPrompt);
    }

    [Fact]
    public void FormatGapMarkdown_includes_smalltalk_fence()
    {
        var diagnostic = new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            "MainPage.xaml",
            10,
            "CustomBlurEffect",
            "Custom Effect 'CustomBlurEffect' on <Entry> was hoisted to ViewModel stub #effect_customBlurEffect.",
            "Port platform drawing.",
            MauiGapSuggestionBuilder.FromDiagnostic(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                "MainPage.xaml",
                10,
                "CustomBlurEffect",
                "msg")));

        var md = MauiGapSuggestionBuilder.FormatGapMarkdown(diagnostic);

        Assert.Contains("```smalltalk", md);
        Assert.Contains("## Suggested Smalltalk", md);
        Assert.Contains("## Agent prompt", md);
        Assert.Contains("CustomBlurEffect", md);
    }

    [Fact]
    public void EnrichResultGaps_fills_missing_suggestions()
    {
        var result = new MauiMigrationResult();
        result.Diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            "App.csproj",
            null,
            "NuGet:Some.Lib",
            "External NuGet package 'Some.Lib' is not automatically migrated."));

        MauiGapSuggestionBuilder.EnrichResultGaps(result);

        Assert.NotNull(result.Diagnostics[0].GapSuggestion);
        Assert.Equal(MauiGapCategory.NuGet, result.Diagnostics[0].GapSuggestion!.Category);
    }
}
