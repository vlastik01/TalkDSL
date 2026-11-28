using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

[Collection("MauiCatalogEnv")]
public class MauiAvatarViewMigrationTests
{
    [Fact]
    public void AvatarView_composes_Card_without_Gap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-avatar-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var catalogDir = Path.Combine(dir, "catalog");
        Directory.CreateDirectory(dir);
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "GravatarPage.xaml"), """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.GravatarPage"
                             x:DataType="local:Vm">
                    <VerticalStackLayout>
                        <mct:AvatarView BorderWidth="2" CornerRadius="32" HeightRequest="128" WidthRequest="128" />
                        <Entry Text="{Binding Email}" />
                    </VerticalStackLayout>
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(dir, "Vm.cs"), """
                using CommunityToolkit.Mvvm.ComponentModel;
                namespace Test;
                public partial class Vm : ObservableObject {
                    [ObservableProperty] public partial string Email { get; set; } = "a@b.com";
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
            Assert.DoesNotContain("[Unsupported MAUI control: AvatarView]", st);
            Assert.Contains("Card new", st);
            Assert.Contains("cornerRadius:", st);
            Assert.DoesNotContain(
                result.Diagnostics,
                d => d.Severity == MauiDiagnosticSeverity.Gap &&
                     d.Subject.Equals("AvatarView", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
