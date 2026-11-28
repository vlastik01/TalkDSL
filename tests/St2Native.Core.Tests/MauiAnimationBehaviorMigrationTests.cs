using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiAnimationBehaviorMigrationTests
{
    private const string SampleXaml = """
        <?xml version="1.0" encoding="utf-8" ?>
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                     xmlns:local="clr-namespace:Test"
                     x:Class="Test.AnimationBehaviorPage"
                     x:DataType="local:AnimationBehaviorViewModel">
            <VerticalStackLayout>
                <Button Text="Click this Button">
                    <Button.Behaviors>
                        <mct:AnimationBehavior EventName="Clicked">
                            <mct:AnimationBehavior.AnimationType>
                                <local:SampleScaleAnimation Length="100" />
                            </mct:AnimationBehavior.AnimationType>
                        </mct:AnimationBehavior>
                    </Button.Behaviors>
                </Button>
                <Entry Placeholder="focus">
                    <Entry.Behaviors>
                        <mct:AnimationBehavior EventName="Focused">
                            <mct:AnimationBehavior.AnimationType>
                                <local:SampleScaleToAnimation Length="100" Scale="1.05" />
                            </mct:AnimationBehavior.AnimationType>
                        </mct:AnimationBehavior>
                        <mct:AnimationBehavior EventName="Unfocused">
                            <mct:AnimationBehavior.AnimationType>
                                <local:SampleScaleToAnimation Length="100" Scale="1" />
                            </mct:AnimationBehavior.AnimationType>
                        </mct:AnimationBehavior>
                    </Entry.Behaviors>
                </Entry>
                <Entry Placeholder="tap">
                    <Entry.Behaviors>
                        <mct:AnimationBehavior AnimateOnTap="{Binding Source={x:Reference AnimateOnTapToggle}, Path=IsToggled}">
                            <mct:AnimationBehavior.AnimationType>
                                <local:SampleScaleAnimation Length="100" />
                            </mct:AnimationBehavior.AnimationType>
                        </mct:AnimationBehavior>
                    </Entry.Behaviors>
                </Entry>
                <Switch x:Name="AnimateOnTapToggle" />
                <Border x:Name="AnimatedBorder" BackgroundColor="LightGreen">
                    <Border.Behaviors>
                        <mct:AnimationBehavior AnimateOnTap="True" AnimateCommand="{Binding AnimateFromViewModelCommand}">
                            <mct:AnimationBehavior.AnimationType>
                                <mct:FadeAnimation Opacity="0.2" />
                            </mct:AnimationBehavior.AnimationType>
                        </mct:AnimationBehavior>
                    </Border.Behaviors>
                </Border>
                <Button Text="Animate the Border above" Command="{Binding TriggerAnimationCommand}" />
            </VerticalStackLayout>
        </ContentPage>
        """;

    private const string SampleVm = """
        using System.Windows.Input;
        using CommunityToolkit.Mvvm.Input;
        namespace Test;
        public partial class AnimationBehaviorViewModel {
            public ICommand? AnimateFromViewModelCommand { get; set; }
            [RelayCommand] void OnTriggerAnimation() { AnimateFromViewModelCommand?.Execute(null); }
        }
        """;

    [Fact]
    public void Hoists_AnimationBehavior_to_animate_chrome_and_Cmd_animate()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-anim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "AnimationBehaviorPage.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(dir, "AnimationBehaviorViewModel.cs"), SampleVm);
            File.WriteAllText(Path.Combine(dir, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var project = MauiProjectScanner.Scan(dir);

            var page = Assert.Single(project.Pages, p => p.PageName.Contains("AnimationBehavior", StringComparison.Ordinal));

            var button = Find(page.RootContent, n => n.ElementName == "Button" && n.Attributes.GetValueOrDefault("Text") == "Click this Button");
            Assert.NotNull(button);
            Assert.True(button!.HoistedAnimations.ContainsKey("animateOnTap"));
            Assert.Equal("scalePulse", button.HoistedAnimations["animateOnTap"].Kind);
            Assert.Equal(1.2, button.HoistedAnimations["animateOnTap"].To);

            var entryFocus = Find(page.RootContent, n => n.ElementName == "Entry" && n.Attributes.GetValueOrDefault("Placeholder") == "focus");
            Assert.NotNull(entryFocus);
            Assert.Equal("scaleTo", entryFocus!.HoistedAnimations["animateOnFocus"].Kind);
            Assert.Equal(1.05, entryFocus.HoistedAnimations["animateOnFocus"].To);
            Assert.Equal(1.0, entryFocus.HoistedAnimations["animateOnBlur"].To);

            var entryTap = Find(page.RootContent, n => n.ElementName == "Entry" && n.Attributes.GetValueOrDefault("Placeholder") == "tap");
            Assert.NotNull(entryTap);
            Assert.Equal("animateOnTapEnabled", entryTap!.AnimateOnTapGateKey);

            var sw = Find(page.RootContent, n => n.ElementName == "Switch");
            Assert.NotNull(sw);
            Assert.True(sw!.Bindings.ContainsKey("IsToggled"));
            Assert.Equal("animateOnTapEnabled", sw.Bindings["IsToggled"].Path);

            var border = Find(page.RootContent, n => n.ElementName == "Border");
            Assert.NotNull(border);
            Assert.Equal("animatedBorder", border!.AnimationKey);
            Assert.Equal("fadePulse", border.HoistedAnimations["animate"].Kind);
            Assert.Equal(0.2, border.HoistedAnimations["animate"].To);
            Assert.Equal(300, border.HoistedAnimations["animate"].Ms);

            var trigger = page.ViewModel!.Commands.First(c => c.MessageSymbol == "triggerAnimation");
            Assert.Contains(trigger.Operations, o => o is AnimateCmdOp a && a.AnimationKey == "animatedBorder");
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
