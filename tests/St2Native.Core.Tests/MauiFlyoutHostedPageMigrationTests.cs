using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiFlyoutHostedPageMigrationTests
{
    [Fact]
    public void FlyoutPage_hosts_menu_page_and_initialize_detail()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-flyout-host-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "maui");
        var outDir = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(mauiDir, "Views"));
        Directory.CreateDirectory(Path.Combine(mauiDir, "ViewModels"));
        Directory.CreateDirectory(Path.Combine(mauiDir, "Services"));

        File.WriteAllText(Path.Combine(mauiDir, "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <UseMaui>true</UseMaui>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "App.xaml"), """
            <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.App" />
            """);
        File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"), """
            namespace Test;
            public partial class App : Application
            {
                public App() { MainPage = new MainView(); }
            }
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Views", "MainView.xaml"), """
            <FlyoutPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                        xmlns:views="clr-namespace:Test.Views"
                        x:Class="Test.Views.MainView">
                <FlyoutPage.Flyout>
                    <views:MenuView />
                </FlyoutPage.Flyout>
                <FlyoutPage.Detail>
                    <ContentPage BackgroundColor="Transparent" />
                </FlyoutPage.Detail>
            </FlyoutPage>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Views", "MenuView.xaml"), """
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.Views.MenuView">
                <Label Text="Hello menu" />
            </ContentPage>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Views", "HomeView.xaml"), """
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.Views.HomeView">
                <Label Text="Hotel home" />
            </ContentPage>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "ViewModels", "MainViewModel.cs"), """
            using System.Threading.Tasks;
            namespace Test;
            public class MainViewModel : ViewModelBase
            {
                public override Task InitializeAsync(object navigationData) =>
                    NavigationService.NavigateToAsync<HomeViewModel>();
            }
            public class HomeViewModel : ViewModelBase { }
            public class MenuViewModel : ViewModelBase { }
            public class ViewModelBase
            {
                public virtual Task InitializeAsync(object navigationData) => Task.CompletedTask;
            }
            public static class NavigationService
            {
                public static Task NavigateToAsync<T>() => Task.CompletedTask;
                public static Task NavigateBackAsync() => Task.CompletedTask;
                public static async Task PushAsync() { await Task.CompletedTask; }
            }
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Services", "NavigationService.cs"), """
            using System.Threading.Tasks;
            namespace Test;
            public class NavigationService
            {
                public Task NavigateBackAsync() => Task.CompletedTask;
                public async Task PushAsync() { await Task.CompletedTask; }
            }
            """);

        try
        {
            MauiMigrator.Migrate(mauiDir, outDir);
            var shared = string.Join("\n", Directory.GetFiles(Path.Combine(outDir, "Shared"), "*.st").Select(File.ReadAllText));
            Assert.DoesNotContain("[Unsupported MAUI control: MenuView]", shared, StringComparison.Ordinal);
            Assert.DoesNotContain("[Unsupported MAUI control: ContentPage]", shared, StringComparison.Ordinal);
            Assert.Contains("MenuViewApp new view: model dispatch: dispatch", shared, StringComparison.Ordinal);
            Assert.Contains("HomeViewApp new view: model dispatch: dispatch", shared, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* temp */ }
        }
    }
}
