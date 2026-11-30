using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiSetFocusOnEntryCompletedMigrationTests
{
    private const string SampleXaml = """
        <?xml version="1.0" encoding="utf-8" ?>
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                     xmlns:local="clr-namespace:Test"
                     x:Class="Test.SetFocusOnEntryCompletedBehaviorPage"
                     x:DataType="local:SetFocusOnEntryCompletedBehaviorViewModel">
            <VerticalStackLayout>
                <Entry
                    x:Name="Entry1"
                    mct:SetFocusOnEntryCompletedBehavior.NextElement="{x:Reference Entry2}"
                    Placeholder="Entry 1"
                    ReturnType="Next" />
                <Entry
                    x:Name="Entry2"
                    mct:SetFocusOnEntryCompletedBehavior.NextElement="{x:Reference Entry3}"
                    Placeholder="Entry 2"
                    ReturnType="Next" />
                <Entry
                    x:Name="Entry3"
                    mct:SetFocusOnEntryCompletedBehavior.NextElement="{x:Reference Entry4}"
                    Placeholder="Entry 3"
                    ReturnType="Next" />
                <Entry x:Name="Entry4" Placeholder="Entry 4" />
            </VerticalStackLayout>
        </ContentPage>
        """;

    private const string SampleVm = """
        namespace Test;
        public partial class SetFocusOnEntryCompletedBehaviorViewModel { }
        """;

    [Fact]
    public void Hoists_NextElement_to_focusKey_and_nextFocusKey()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-focus-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "SetFocusOnEntryCompletedBehaviorPage.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(dir, "SetFocusOnEntryCompletedBehaviorViewModel.cs"), SampleVm);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var project = MauiProjectScanner.Scan(dir);
            var page = Assert.Single(project.Pages, p =>
                p.PageName.Contains("SetFocusOnEntryCompleted", StringComparison.Ordinal));

            var e1 = Find(page.RootContent, n => n.Attributes.GetValueOrDefault("Name") == "Entry1"
                || n.Attributes.GetValueOrDefault("x:Name") == "Entry1");
            var e2 = Find(page.RootContent, n => n.Attributes.GetValueOrDefault("Name") == "Entry2"
                || n.Attributes.GetValueOrDefault("x:Name") == "Entry2");
            var e3 = Find(page.RootContent, n => n.Attributes.GetValueOrDefault("Name") == "Entry3"
                || n.Attributes.GetValueOrDefault("x:Name") == "Entry3");
            var e4 = Find(page.RootContent, n => n.Attributes.GetValueOrDefault("Name") == "Entry4"
                || n.Attributes.GetValueOrDefault("x:Name") == "Entry4");

            Assert.NotNull(e1);
            Assert.NotNull(e2);
            Assert.NotNull(e3);
            Assert.NotNull(e4);

            Assert.Equal("entry1", e1!.Attributes["focusKey"]);
            Assert.Equal("entry2", e1.Attributes["nextFocusKey"]);
            Assert.Equal("entry2", e2!.Attributes["focusKey"]);
            Assert.Equal("entry3", e2.Attributes["nextFocusKey"]);
            Assert.Equal("entry3", e3!.Attributes["focusKey"]);
            Assert.Equal("entry4", e3.Attributes["nextFocusKey"]);
            Assert.Equal("entry4", e4!.Attributes["focusKey"]);
            Assert.False(e4.Attributes.ContainsKey("nextFocusKey"));

            Assert.Contains(
                project.HoistedInteractions,
                h => h.SourceType.Contains("SetFocusOnEntryCompleted", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* temp cleanup */ }
        }
    }

    [Fact]
    public void Emitter_writes_focusKey_and_nextFocusKey_cascades()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-focus-emit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "SetFocusOnEntryCompletedBehaviorPage.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(dir, "SetFocusOnEntryCompletedBehaviorViewModel.cs"), SampleVm);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var project = MauiProjectScanner.Scan(dir);
            var emitted = SmallSharpMvuEmitter.Emit(project);
            Assert.Contains("focusKey: #entry1", emitted.AppStSource, StringComparison.Ordinal);
            Assert.Contains("nextFocusKey: #entry2", emitted.AppStSource, StringComparison.Ordinal);
            Assert.Contains("focusKey: #entry4", emitted.AppStSource, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* temp cleanup */ }
        }
    }

    private static MauiXamlNode? Find(MauiXamlNode? node, Func<MauiXamlNode, bool> pred)
    {
        if (node is null) return null;
        if (pred(node)) return node;
        foreach (var c in node.Children)
        {
            var f = Find(c, pred);
            if (f is not null) return f;
        }
        return null;
    }
}
