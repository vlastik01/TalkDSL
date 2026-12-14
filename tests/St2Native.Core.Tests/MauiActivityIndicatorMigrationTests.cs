using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiActivityIndicatorMigrationTests
{
    private const string SampleXaml = """
        <?xml version="1.0" encoding="utf-8" ?>
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:local="clr-namespace:Test"
                     x:Class="Test.ByteArrayPage"
                     x:DataType="local:ByteArrayViewModel">
            <VerticalStackLayout>
                <Button Text="Download Image" Command="{Binding DownloadDotNetBotImageCommand}" />
                <ActivityIndicator Color="#1976D2"
                                   IsRunning="{Binding IsDownloadingImage}"
                                   IsVisible="{Binding IsDownloadingImage}" />
            </VerticalStackLayout>
        </ContentPage>
        """;

    private const string SampleVm = """
        using CommunityToolkit.Mvvm.ComponentModel;
        using CommunityToolkit.Mvvm.Input;
        namespace Test;
        public partial class ByteArrayViewModel : ObservableObject {
            [ObservableProperty] public partial bool IsDownloadingImage { get; set; }
            [RelayCommand] void DownloadDotNetBotImage() { IsDownloadingImage = true; }
        }
        """;

    [Fact]
    public void ActivityIndicator_emits_widget_with_isRunning_from_IsRunning()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-actind-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "ByteArrayPage.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(dir, "ByteArrayViewModel.cs"), SampleVm);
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

            Assert.DoesNotContain("[Unsupported MAUI control: ActivityIndicator]", st);
            Assert.Contains("Spinner new", st);
            Assert.Contains("isRunning: (model at: #isDownloadingImage)", st);
            Assert.Contains("#1976D2", st);
            Assert.DoesNotContain("Downloading…", st);
            Assert.DoesNotContain("ActivityIndicator new", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("ActivityIndicator", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
