using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>Serializes tests that mutate <see cref="MauiResolvedGapStore.CatalogEnvVar"/>.</summary>
[CollectionDefinition("MauiCatalogEnv", DisableParallelization = true)]
public class MauiCatalogEnvCollection;

[Collection("MauiCatalogEnv")]
public class MauiResolvedGapRemigrateTests
{
    [Fact]
    public void TryExtractMatchBranch_ignores_apostrophes_inside_double_quoted_comments()
    {
        var shared = """
            FooApp >> update: msg model: model [
                ^ msg match: #{
                    #saveFileInstance -> [
                        "TODO (MAUI): await Toast.Make('File is saved: {path}').Show();"
                        model at: #status putImmutable: 'saveFileInstance fired'
                    ].
                    #_ -> [ model ]
                }
            ]

            FooApp >> view: model dispatch: dispatch [
                ^ Label new text: 'ok'; yourself
            ]
            """;
        Assert.True(MauiResolvedGapStore.TryExtractMatchBranch(shared, "saveFileInstance", out var branch));
        Assert.Contains("saveFileInstance fired", branch);
        Assert.DoesNotContain("FooApp >> view", branch);
        Assert.True(branch.Length < 400, $"branch too long ({branch.Length}) — comment apostrophe leak?");
    }

    [Fact]
    public void Catalog_publishes_and_applies_to_other_project()
    {
        var catalogDir = Path.Combine(Path.GetTempPath(), "ss-cat-" + Guid.NewGuid().ToString("N"));
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            Directory.CreateDirectory(catalogDir);
            File.WriteAllText(Path.Combine(catalogDir, "AddNewLineCommand.md"), """
                # Migration gap — AddNewLineCommand

                - **Status:** Resolved in catalog.

                ## Implemented Smalltalk

                ```smalltalk
                #addNewLine -> [
                    model at: #lines putImmutable: ((model at: #lines) addImmutable: 'FROM_CATALOG')
                ].
                ```
                """);

            // Project B: leave AddNewLine as an unsupported-looking command that still emits #addNewLine
            // with a hollow status stub if lowering fails — force hollow by using a different pattern.
            // Use the DrawingLine pattern; lowering may emit a rich branch — ApplyCatalog only
            // replaces hollow stubs. Seed Shared with a hollow branch via a command that stays TODO.
            var dir = Path.Combine(Path.GetTempPath(), "ss-projb-" + Guid.NewGuid().ToString("N"));
            var outDir = Path.Combine(dir, "out");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "Page.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.Page"
                             x:DataType="local:Vm">
                    <Button Text="Add" Command="{Binding AddNewLineCommand}" />
                </ContentPage>
                """);
            // Intentionally opaque body so analyzer emits Unsupported → hollow status stub.
            File.WriteAllText(Path.Combine(dir, "Vm.cs"), """
                using System.Windows.Input;
                namespace Test;
                public class Vm {
                    public ICommand AddNewLineCommand { get; }
                    public Vm() {
                        AddNewLineCommand = new Command(() => {
                            SomeUnknownApi.DoThing();
                        });
                    }
                }
                """);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var result = MauiMigrator.Migrate(dir, outDir);
            var st = File.ReadAllText(Directory.EnumerateFiles(Path.Combine(outDir, "Shared"), "*.st").Single());
            Assert.Contains("FROM_CATALOG", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(catalogDir, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void PublishOutputToCatalog_copies_resolved_markdown()
    {
        var catalogDir = Path.Combine(Path.GetTempPath(), "ss-pub-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(Path.GetTempPath(), "ss-out-" + Guid.NewGuid().ToString("N"));
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            var gaps = Path.Combine(outDir, "MigrationGaps");
            Directory.CreateDirectory(gaps);
            File.WriteAllText(Path.Combine(gaps, "FooCommand.md"), """
                # Migration gap — FooCommand
                - **Status:** Resolved locally.
                ## Implemented Smalltalk
                ```smalltalk
                #foo -> [ model ]
                ```
                """);
            var n = MauiResolvedGapStore.PublishOutputToCatalog(outDir);
            Assert.True(n >= 1);
            Assert.True(File.Exists(Path.Combine(catalogDir, "FooCommand.md")));
            Assert.Contains(
                MauiResolvedGapStore.LoadCatalog(),
                r => r.Subject.Equals("FooCommand", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(catalogDir, recursive: true); } catch { /* best-effort */ }
            try { Directory.Delete(outDir, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void LoadResolved_reads_Status_Resolved_markdown()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-loadres-" + Guid.NewGuid().ToString("N"));
        var gaps = Path.Combine(dir, "MigrationGaps");
        Directory.CreateDirectory(gaps);
        try
        {
            File.WriteAllText(Path.Combine(gaps, "AddNewLineCommand.md"),
                "# Migration gap — AddNewLineCommand\n\n- **Status:** Resolved in Shared.\n");
            var loaded = MauiResolvedGapStore.LoadResolved(dir);
            Assert.Single(loaded);
            Assert.Equal("AddNewLineCommand", loaded[0].Subject);
            Assert.True(MauiResolvedGapStore.IsResolvedMarkdown(loaded[0].Markdown));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void LoadBundledCatalog_includes_shipped_gap_resolutions()
    {
        var bundled = MauiResolvedGapStore.LoadBundledCatalog();
        Assert.Contains(bundled, r => r.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("AvatarView", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("AppShell", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("ActivityIndicator", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("CameraView", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("CarouselView", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("ChangeColor", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("ChangeLayout", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("CharactersValidationBehavior", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(bundled, r => r.Subject.Equals("CheckBox", StringComparison.OrdinalIgnoreCase));
        var addNew = bundled.First(r => r.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("addImmutable:", MauiResolvedGapStore.ExtractImplementationSmalltalk(addNew.Markdown));
    }

    [Fact]
    public void LoadCatalog_without_env_merges_bundled()
    {
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, null);
        try
        {
            var catalog = MauiResolvedGapStore.LoadCatalog();
            Assert.Contains(catalog, r => r.Subject.Equals("AppShell", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
        }
    }

    [Fact]
    public void Remigrate_preserves_Status_Resolved_gap_and_Shared_branch()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-resgap-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(dir, "maui");
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(mauiDir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);

        try
        {
            File.WriteAllText(Path.Combine(mauiDir, "DrawingViewPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DrawingViewPage"
                             x:DataType="local:DrawingViewViewModel">
                    <Button Text="Add new line" Command="{Binding AddNewLineCommand}" />
                </ContentPage>
                """);

            File.WriteAllText(Path.Combine(mauiDir, "DrawingViewViewModel.cs"), """
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                using CommunityToolkit.Maui.Core.Views;
                using CommunityToolkit.Maui.Views;
                namespace Test;
                public class DrawingViewViewModel {
                    public ObservableCollection<IDrawingLine> Lines { get; } = new();
                    public double CanvasWidth { get; set; }
                    public double CanvasHeight { get; set; }
                    public ICommand AddNewLineCommand { get; }
                    public DrawingViewViewModel() {
                        AddNewLineCommand = new Command<DrawingView>(drawingView => {
                            var width = double.IsNaN(drawingView.Width) || drawingView.Width <= 1 ? 200 : drawingView.Width;
                            var height = double.IsNaN(drawingView.Height) || drawingView.Height <= 1 ? 200 : drawingView.Height;
                            Lines.Add(new DrawingLine() { LineWidth = 10 });
                        });
                    }
                }
                """);

            File.WriteAllText(Path.Combine(mauiDir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            // First migrate
            var first = MauiMigrator.Migrate(mauiDir, outDir);
            Assert.True(first.GeneratedFiles.Any(f => f.EndsWith(".st", StringComparison.OrdinalIgnoreCase)));

            var gapsDir = Path.Combine(outDir, "MigrationGaps");
            Directory.CreateDirectory(gapsDir);
            // Mark AddNewLine as resolved with a distinctive Shared branch we'll look for after remigrate.
            File.WriteAllText(Path.Combine(gapsDir, "AddNewLineCommand.md"), """
                # Migration gap — AddNewLineCommand

                - **Category:** `Other`
                - **Source:** `DrawingViewViewModel.cs:30`
                - **Message:** test
                - **Status:** Resolved in Shared (hand fix).

                ## Suggested Smalltalk
                ```smalltalk
                #addNewLine -> [ model ]
                ```
                """);

            var sharedPath = Directory.EnumerateFiles(Path.Combine(outDir, "Shared"), "*.st").Single();
            var shared = File.ReadAllText(sharedPath);
            var custom =
                "#addNewLine -> [\n" +
                "            | next |\n" +
                "            next := model at: #lines putImmutable: ((model at: #lines) addImmutable: 'PRESERVED_LINE').\n" +
                "            next\n" +
                "        ].";
            if (MauiResolvedGapStore.TryExtractMatchBranch(shared, "addNewLine", out _))
                shared = MauiResolvedGapStore.ReplaceMatchBranch(shared, "addNewLine", custom);
            else
                shared = shared.Replace(
                    "#_ -> [ model ]",
                    custom + "\n        #_ -> [ model ]",
                    StringComparison.Ordinal);
            File.WriteAllText(sharedPath, shared);
            Assert.Contains("PRESERVED_LINE", File.ReadAllText(sharedPath));

            // Remigrate
            var resolvedBefore = MauiResolvedGapStore.LoadResolved(outDir);
            Assert.Contains(resolvedBefore, r => r.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase));

            var second = MauiMigrator.Migrate(mauiDir, outDir);
            var shared2 = File.ReadAllText(sharedPath);
            Assert.True(
                shared2.Contains("PRESERVED_LINE", StringComparison.Ordinal),
                "Expected remigrate to preserve hand-fixed #addNewLine branch. Shared tail:\n" +
                shared2[^Math.Min(1200, shared2.Length)..]);

            var resolvedMd = File.ReadAllText(Path.Combine(gapsDir, "AddNewLineCommand.md"));
            Assert.True(MauiResolvedGapStore.IsResolvedMarkdown(resolvedMd));

            Assert.DoesNotContain(
                second.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase));
            // Remigrate should also publish into the catalog for other projects.
            Assert.True(Directory.Exists(catalogDir));
            Assert.True(
                File.Exists(Path.Combine(catalogDir, "AddNewLineCommand.md")) ||
                MauiResolvedGapStore.LoadCatalog().Any(r =>
                    r.Subject.Equals("AddNewLineCommand", StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void AddNewLine_DrawingLine_lowers_without_Gap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-addline-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(dir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "DrawingViewPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DrawingViewPage"
                             x:DataType="local:DrawingViewViewModel">
                    <Button Text="Add" Command="{Binding AddNewLineCommand}" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(dir, "DrawingViewViewModel.cs"), """
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                using CommunityToolkit.Maui.Core.Views;
                using CommunityToolkit.Maui.Views;
                namespace Test;
                public class DrawingViewViewModel {
                    public ObservableCollection<IDrawingLine> Lines { get; } = new();
                    public double CanvasWidth { get; set; }
                    public double CanvasHeight { get; set; }
                    public ICommand AddNewLineCommand { get; }
                    public DrawingViewViewModel() {
                        AddNewLineCommand = new Command<DrawingView>(drawingView => {
                            var width = double.IsNaN(drawingView.Width) || drawingView.Width <= 1 ? 200 : drawingView.Width;
                            var height = double.IsNaN(drawingView.Height) || drawingView.Height <= 1 ? 200 : drawingView.Height;
                            Lines.Add(new DrawingLine() { LineWidth = 10 });
                        });
                    }
                }
                """);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var result = MauiMigrator.Migrate(dir, outDir);
            var st = File.ReadAllText(result.GeneratedFiles.First(f => f.Contains("Shared") && f.EndsWith(".st")));
            Assert.Contains("#addNewLine", st);
            Assert.Contains("addImmutable:", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Contains("AddNewLine", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
