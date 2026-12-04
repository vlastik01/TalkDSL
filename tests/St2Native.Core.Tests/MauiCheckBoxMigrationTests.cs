using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

[Collection("MauiCatalogEnv")]
public class MauiCheckBoxMigrationTests
{
    [Fact]
    public void CheckBox_composes_Switch_without_Gap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-checkbox-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(dir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "BoolPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.BoolPage"
                             x:DataType="local:Vm">
                    <VerticalStackLayout>
                        <CheckBox IsChecked="{Binding IsChecked}" />
                        <CheckBox x:Name="LocalBox" />
                    </VerticalStackLayout>
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(dir, "Vm.cs"), """
                using CommunityToolkit.Mvvm.ComponentModel;
                namespace Test;
                public partial class Vm : ObservableObject {
                    [ObservableProperty] public partial bool IsChecked { get; set; }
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
            Assert.DoesNotContain("[Unsupported MAUI control: CheckBox]", st);
            Assert.Contains("Switch new", st);
            Assert.Contains("isOn:", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("CheckBox", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
