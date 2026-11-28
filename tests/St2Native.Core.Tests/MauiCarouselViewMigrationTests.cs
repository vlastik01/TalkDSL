using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

[Collection("MauiCatalogEnv")]
public class MauiCarouselViewMigrationTests
{
    [Fact]
    public void CarouselView_composes_ListView_without_Gap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-carousel-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(dir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "CarouselPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CarouselPage"
                             x:DataType="local:Vm">
                    <CarouselView HeightRequest="275" ItemsSource="{Binding ItemSource}" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(dir, "Vm.cs"), """
                using System.Collections.ObjectModel;
                using CommunityToolkit.Mvvm.ComponentModel;
                namespace Test;
                public partial class Vm : ObservableObject {
                    public ObservableCollection<string> ItemSource { get; } = new() { "A", "B" };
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
            Assert.DoesNotContain("[Unsupported MAUI control: CarouselView]", st);
            Assert.Contains("ListView new", st);
            Assert.Contains("selectCarouselItem", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("CarouselView", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
