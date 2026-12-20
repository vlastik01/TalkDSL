using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Locks DisplayAlert / ActionSheet / Prompt → MVU `#popupKind` + `ModalLayer` catalog fill.
/// Fresh migrate of DisplayAlertAsync does not emit hollow stubs yet; remigrate still applies
/// catalog branches onto matching `#alertSimpleClicked` (etc.) stubs when present.
/// </summary>
public class DisplayAlertActionSheetPromptBundledTests
{
    [Fact]
    public void Bundled_gap_defines_popup_kind_handlers_and_modal_layer()
    {
        var gap = MauiResolvedGapStore.LoadBundledCatalog()
            .FirstOrDefault(g => g.Subject.Contains("DisplayAlert", StringComparison.OrdinalIgnoreCase)
                || (g.PreferredFileName ?? "").Contains("DisplayAlert", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(gap);

        var fence = MauiResolvedGapStore.ExtractImplementationSmalltalk(gap!.Markdown);
        Assert.Contains("#alertSimpleClicked ->", fence, StringComparison.Ordinal);
        Assert.Contains("#popupKind", fence, StringComparison.Ordinal);
        Assert.Contains("The alert was closed.", fence, StringComparison.Ordinal);
        Assert.Contains("You have been alerted", fence, StringComparison.Ordinal);
        Assert.Contains("ActionSheet: Send to?", fence, StringComparison.Ordinal);
        Assert.Contains("What''s your name?", fence, StringComparison.Ordinal);
        Assert.Contains("#popupAccept ->", fence, StringComparison.Ordinal);
        Assert.Contains("#popupCancel ->", fence, StringComparison.Ordinal);
        Assert.Contains("ModalLayer new", gap.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_fills_hollow_alert_simple_stub()
    {
        var catalog = MauiResolvedGapStore.LoadBundledCatalog();
        var hollow = """
            AlertPageApp >> update: msg model: model [
                <protocol: 'mvu-lifecycle'>
                | rawType msgType |
                rawType := msg at: #type.
                msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
                ^ msgType match: #{
                    #alertSimpleClicked -> [
                        "TODO: migrate DisplayAlertAsync"
                        model
                    ].
                    #_ -> [ model ]
                }
            ]
            """;
        var filled = MauiResolvedGapStore.ApplyCatalogImplementations(hollow, catalog);
        Assert.Contains("#popupKind putImmutable: #alertSimple", filled, StringComparison.Ordinal);
        Assert.Contains("You have been alerted", filled, StringComparison.Ordinal);
        Assert.False(
            MauiResolvedGapStore.TryExtractMatchBranch(filled, "alertSimpleClicked", out var branch)
            && MauiResolvedGapStore.IsHollowTodoBranch(branch));
    }
}
