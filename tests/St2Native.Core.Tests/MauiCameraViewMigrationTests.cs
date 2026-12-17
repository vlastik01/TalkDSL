using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

[Collection("MauiCatalogEnv")]
public class MauiCameraViewMigrationTests
{
    [Fact]
    public void CameraView_composes_Card_without_Gap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-camera-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(dir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "CameraPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CameraPage"
                             x:DataType="local:Vm">
                    <VerticalStackLayout>
                        <mct:CameraView
                            IsTorchOn="{Binding IsTorchOn}"
                            ZoomFactor="{Binding CurrentZoom}"
                            SelectedCamera="{Binding SelectedCamera}" />
                    </VerticalStackLayout>
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(dir, "Vm.cs"), """
                using CommunityToolkit.Mvvm.ComponentModel;
                namespace Test;
                public partial class Vm : ObservableObject {
                    [ObservableProperty] public partial bool IsTorchOn { get; set; }
                    [ObservableProperty] public partial double CurrentZoom { get; set; } = 1;
                    [ObservableProperty] public partial string SelectedCamera { get; set; } = "Back";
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
            Assert.DoesNotContain("[Unsupported MAUI control: CameraView]", st);
            Assert.Contains("CameraView new", st);
            Assert.Contains("isPreviewing:", st);
            Assert.Contains("captureSeq:", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("CameraView", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
