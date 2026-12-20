using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiHomeCarouselIndicatorMigrationTests
{
    [Fact]
    public void Home_carousel_indicator_follows_notifications_and_flyout_forwards_updates()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-home-carousel-" + Guid.NewGuid().ToString("N"));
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
                <Grid>
                    <CarouselView ItemsSource="{Binding Notifications}"
                                  IndicatorView="CarouselIndicator">
                        <CarouselView.ItemTemplate>
                            <DataTemplate>
                                <Label Text="{Binding Text}" />
                            </DataTemplate>
                        </CarouselView.ItemTemplate>
                    </CarouselView>
                    <IndicatorView x:Name="CarouselIndicator"
                                   HorizontalOptions="Center"
                                   VerticalOptions="End"
                                   Margin="0,0,0,8"
                                   IndicatorColor="#80FFFFFF"
                                   SelectedIndicatorColor="White" />
                </Grid>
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
            public class HomeViewModel : ViewModelBase
            {
                public object Notifications { get; set; }
            }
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
            Assert.Contains("animals := (model at: #notifications)", shared, StringComparison.Ordinal);
            Assert.Contains("carouselDotCount: dots", shared, StringComparison.Ordinal);
            Assert.Contains("#80FFFFFF", shared, StringComparison.Ordinal);
            Assert.Contains("#FFFFFF", shared, StringComparison.Ordinal);
            Assert.Contains("#swipeToIndicator -> [", shared, StringComparison.Ordinal);
            Assert.Contains("next := model at: #indicatorIndex putImmutable: idx.", shared, StringComparison.Ordinal);
            Assert.Contains("^ next withCmd: (Cmd swipe: #indicatorCarousel to: idx)", shared, StringComparison.Ordinal);
            Assert.Contains("pageKey: #indicatorDots;", shared, StringComparison.Ordinal);
            Assert.DoesNotContain("pageKey: (#indicatorDots , (highlight asString))", shared, StringComparison.Ordinal);
            Assert.DoesNotContain("indicatorDots: model dispatch: dispatch [\n    <protocol: 'ui-views'>\n    | animals visible highlight |\n    animals := (model at: #animals)", shared, StringComparison.Ordinal);
            Assert.Contains("HomeViewApp new update: msg model: model", shared, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* temp */ }
        }
    }
}
