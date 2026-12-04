using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiAddItemMigrationTests
{
    private const string SampleXaml = """
        <?xml version="1.0" encoding="utf-8" ?>
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:local="clr-namespace:Test"
                     x:Class="Test.UniformItemsLayoutPage"
                     x:DataType="local:UniformItemsLayoutViewModel">
            <VerticalStackLayout>
                <Button Text="Add Random item" Command="{Binding AddItemCommand}" />
                <Button Text="Clear items" Command="{Binding ClearItemCommand}" />
                <CollectionView ItemsSource="{Binding Items}" />
            </VerticalStackLayout>
        </ContentPage>
        """;

    private const string SampleVm = """
        using System.Collections.ObjectModel;
        using CommunityToolkit.Mvvm.Input;
        namespace Test;
        public partial class UniformItemsLayoutViewModel {
            public ObservableCollection<string> Items { get; } = [];
            [RelayCommand]
            void AddItem()
            {
                Items.Add(Path.GetRandomFileName());
            }
            [RelayCommand]
            void ClearItem()
            {
                Items.Clear();
            }
        }
        """;

    [Fact]
    public void AddItem_PathGetRandomFileName_lowers_to_addImmutable()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-additem-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "UniformItemsLayoutPage.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(dir, "UniformItemsLayoutViewModel.cs"), SampleVm);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var result = MauiMigrator.Migrate(dir, outDir);
            var stPath = result.GeneratedFiles.First(f => f.EndsWith(".st", StringComparison.OrdinalIgnoreCase)
                                                         && f.Contains("Shared", StringComparison.Ordinal));
            var st = File.ReadAllText(stPath);

            Assert.Contains("#addItem", st);
            Assert.Contains("addImmutable:", st);
            Assert.Contains("rnd", st);
            Assert.DoesNotContain("TODO (MAUI line", st.Contains("#addItem")
                ? ExtractBranch(st, "#addItem")
                : "");
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Contains("AddItem", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    private static string ExtractBranch(string st, string symbol)
    {
        var idx = st.IndexOf(symbol, StringComparison.Ordinal);
        if (idx < 0) return st;
        var end = st.IndexOf("#_", idx, StringComparison.Ordinal);
        return end > idx ? st[idx..end] : st[idx..];
    }
}
