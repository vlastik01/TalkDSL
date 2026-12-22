using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

[Collection("MauiCatalogEnv")]
public class MauiXamarinSolutionMigrateTests
{
    [Fact]
    public void Solution_folder_migrate_copies_android_head_images_and_reads_TheShell()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-xamarin-sln-" + Guid.NewGuid().ToString("N"));
        var shared = Path.Combine(root, "Demo.Mobile");
        var android = Path.Combine(root, "Demo.Mobile.Android");
        var outDir = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(shared, "Features", "Home"));
        Directory.CreateDirectory(Path.Combine(shared, "Features", "Shell"));
        Directory.CreateDirectory(Path.Combine(android, "Resources", "drawable-xxhdpi"));
        Directory.CreateDirectory(Path.Combine(root, "Resources", "Images"));

        File.WriteAllText(Path.Combine(shared, "Demo.Mobile.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>netstandard2.0</TargetFramework>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(shared, "App.xaml"), """
            <Application xmlns="http://xamarin.com/schemas/2014/forms"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Demo.App" />
            """);
        File.WriteAllText(Path.Combine(shared, "App.xaml.cs"), """
            namespace Demo;
            public partial class App : Application
            {
                public App() { MainPage = new TheShell(); }
            }
            """);
        File.WriteAllText(Path.Combine(shared, "Features", "Home", "HomePage.xaml"), """
            <?xml version="1.0" encoding="utf-8" ?>
            <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Demo.HomePage">
                <Image Source="logo_header_b" />
            </ContentPage>
            """);
        File.WriteAllText(Path.Combine(shared, "Features", "Shell", "TheShell.xaml"), """
            <?xml version="1.0" encoding="utf-8" ?>
            <Shell xmlns="http://xamarin.com/schemas/2014/forms"
                   xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                   xmlns:home="clr-namespace:Demo"
                   x:Class="Demo.TheShell">
                <FlyoutItem Title="Home" Route="home">
                    <ShellContent ContentTemplate="{DataTemplate home:HomePage}" />
                </FlyoutItem>
                <MenuItem Text="Settings" />
            </Shell>
            """);
        File.WriteAllBytes(
            Path.Combine(android, "Resources", "drawable-xxhdpi", "logo_header_b.png"),
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        File.WriteAllBytes(
            Path.Combine(android, "Resources", "drawable-xxhdpi", "cart.png"),
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        File.WriteAllBytes(
            Path.Combine(root, "Resources", "Images", "header.jpg"),
            [0xFF, 0xD8, 0xFF, 0xD9]);

        try
        {
            var result = MauiMigrator.Migrate(root, outDir);
            Assert.True(result.ValidationSucceeded, result.ValidationError);
            Assert.True(File.Exists(Path.Combine(outDir, "Assets", "logo_header_b.png")));
            Assert.True(File.Exists(Path.Combine(outDir, "Assets", "cart.png")));
            Assert.True(File.Exists(Path.Combine(outDir, "Assets", "header.jpg")));
            var appSt = result.GeneratedFiles.First(f => f.Contains("Shared") && f.EndsWith(".st") &&
                !f.EndsWith("NavStackChrome.st") && !f.EndsWith("ModalPageChrome.st") && !f.EndsWith("Anim.st"));
            var sharedSt = File.ReadAllText(appSt);
            Assert.Contains("HomePage", sharedSt);
            Assert.DoesNotContain("TheShellPage", sharedSt);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
