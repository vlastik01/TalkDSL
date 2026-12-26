using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// CI gate: batch-1 Live parity behaviors remigrate to non-hollow / prop-correct Shared ST.
/// Uses bundled catalog (seeded into an isolated env dir) via <see cref="MauiMigrator.Migrate"/>.
/// </summary>
[Collection("MauiCatalogEnv")]
public class MauiBehaviorRemigrateContractTests
{
    public static IEnumerable<object[]> Batch1Contracts()
        => MauiBehaviorRemigrateContracts.Batch1.Select(c => new object[] { c.Subject });

    [Theory]
    [MemberData(nameof(Batch1Contracts))]
    public void Remigrate_satisfies_batch1_contract(string subject)
    {
        var contract = MauiBehaviorRemigrateContracts.Batch1
            .First(c => c.Subject.Equals(subject, StringComparison.Ordinal));

        var root = Path.Combine(Path.GetTempPath(), "ss-beh-contract-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "maui");
        var outDir = Path.Combine(root, "out");
        var catalogDir = Path.Combine(root, "catalog");
        Directory.CreateDirectory(mauiDir);
        Directory.CreateDirectory(catalogDir);

        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, catalogDir);
        try
        {
            SeedCatalogFromBundled(catalogDir);
            WriteMinimalFixture(mauiDir, subject);

            var result = MauiMigrator.Migrate(mauiDir, outDir);
            var sharedDir = Path.Combine(outDir, "Shared");
            var sharedFiles = Directory.EnumerateFiles(sharedDir, "*.st").OrderBy(f => f).ToList();
            Assert.NotEmpty(sharedFiles);
            // Helpers (ModalPageChrome.st / Anim.st / NavStackChrome.st) sit beside the app .st.
            var shared = string.Join("\n", sharedFiles.Select(File.ReadAllText));
            foreach (var needle in contract.RequiredSubstrings)
            {
                Assert.True(
                    shared.Contains(needle, StringComparison.Ordinal),
                    $"Contract '{subject}' missing substring '{needle}' in Shared.");
            }

            if (subject.Equals("TriggersParity", StringComparison.Ordinal))
            {
                // Host owns the fade; a focusedKey round-trip rebuilds the tree and kills the tween.
                Assert.DoesNotContain("#focusedKey", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("#blurFocus", shared, StringComparison.Ordinal);
            }

            if (subject.Equals("DataTemplateHome", StringComparison.Ordinal))
            {
                // AppThemeBinding cards follow #isDarkTheme; this home page has no theme Switch.
                Assert.DoesNotContain("switch_Toggled", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("Light theme", shared, StringComparison.Ordinal);
                // Gallery cards dispatch #pushPage; NavigateCommand must not leave a hollow stub.
                Assert.DoesNotContain("navigate fired", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("#navigate ->", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("#status ->", shared, StringComparison.Ordinal);
            }

            if (subject.Equals("VideoTransport", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("[Unsupported MAUI control: PositionSlider]", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("#statusTrigger", shared, StringComparison.Ordinal);
                // Clicked="OnPlayPauseButtonClicked" is a transport command, not the Button click-counter demo.
                Assert.DoesNotContain("#clickCount", shared, StringComparison.Ordinal);
                // #status is the player's VideoStatus; the AppTheme switch must not overwrite it with a label.
                Assert.DoesNotContain("#status putImmutable: (dark", shared, StringComparison.Ordinal);
            }

            if (subject.Equals("VideoSourceSelection", StringComparison.Ordinal))
                Assert.DoesNotContain("NavStackChrome withNav: #push", shared, StringComparison.Ordinal);

            if (subject.Equals("VideoPlayback", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("[Unsupported MAUI control: Video]", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("{StaticResource Sintel}", shared, StringComparison.Ordinal);
                Assert.True(File.Exists(Path.Combine(outDir, "Assets", "AppleVideo.mp4")));
            }

            if (subject.Equals("LocalizedResxStrings", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("AppResources.", shared, StringComparison.Ordinal);
                Assert.True(File.Exists(Path.Combine(outDir, "Assets", "flag.png")));
            }

            if (subject.Equals("LabelColorResourceName", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("text: '#16A34A'", shared, StringComparison.Ordinal);
                Assert.DoesNotContain("text: '#3B82F6'", shared, StringComparison.Ordinal);
            }

            if (subject.Equals("ButtonPressedChrome", StringComparison.Ordinal))
            {
                var settingsAt = shared.IndexOf("text: 'Settings'", StringComparison.Ordinal);
                Assert.True(settingsAt >= 0, "Settings button missing.");
                var settingsSlice = shared.Substring(settingsAt, Math.Min(480, shared.Length - settingsAt));
                Assert.Contains("pressedOpacity: 0.7", settingsSlice, StringComparison.Ordinal);
                Assert.DoesNotContain("#3E1DB0", settingsSlice, StringComparison.Ordinal);
            }

            if (subject.Equals("PageScopedImplicitButton", StringComparison.Ordinal))
            {
                var searchAt = shared.IndexOf("text: 'Search'", StringComparison.Ordinal);
                Assert.True(searchAt >= 0, "Search button missing.");
                var searchSlice = shared.Substring(searchAt, Math.Min(420, shared.Length - searchAt));
                Assert.Contains("fontSize: 16", searchSlice, StringComparison.Ordinal);
                Assert.Contains("Light=#512BD4", searchSlice, StringComparison.Ordinal);
                Assert.DoesNotContain("fontSize: 28", searchSlice, StringComparison.Ordinal);
                Assert.DoesNotContain("Light=#ECE7FF", searchSlice, StringComparison.Ordinal);
            }

            foreach (var symbol in contract.RequiredNonHollowSymbols)
            {
                Assert.True(
                    MauiResolvedGapStore.TryExtractMatchBranch(shared, symbol, out var branch),
                    $"Contract '{subject}' missing match branch #{symbol}.");
                Assert.False(
                    MauiResolvedGapStore.IsHollowTodoBranch(branch),
                    $"Contract '{subject}' still has hollow #{symbol} after ApplyCatalogImplementations.");
            }

            // Migrate should still complete even if unrelated gaps remain.
            Assert.True(result.GeneratedFiles.Count > 0);
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void Registry_batch1_covers_expected_subjects()
    {
        var subjects = MauiBehaviorRemigrateContracts.Batch1
            .Select(c => c.Subject)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("SelectAllOnFocusBehavior", subjects);
        Assert.Contains("FocusBorderEffect", subjects);
        Assert.Contains("CalculatorGridDisplay", subjects);
        Assert.Contains("SetFocusOnEntryCompletedBehavior", subjects);
        Assert.Contains("IconTintColorBehavior", subjects);
        Assert.Contains("EmailValidationBehavior", subjects);
        Assert.Contains("UriValidationBehavior", subjects);
        Assert.Contains("UserStoppedTypingBehavior", subjects);
        Assert.Contains("MaskedBehavior", subjects);
        Assert.Contains("NumericValidationBehavior", subjects);
        Assert.Contains("MultiValidationBehavior", subjects);
        Assert.Contains("RequiredStringValidationBehavior", subjects);
        Assert.Contains("TextValidationBehavior", subjects);
        Assert.Contains("StatusBarBehavior", subjects);
        Assert.Contains("Slider", subjects);
        Assert.Contains("Stepper", subjects);
        Assert.Contains("ProgressBar", subjects);
        Assert.Contains("RadioButton", subjects);
        Assert.Contains("TouchBehavior", subjects);
        Assert.Contains("ImageTouchBehavior", subjects);
        Assert.Contains("ByteArrayToImageSourceConverter", subjects);
        Assert.Contains("ColorsConverter", subjects);
        Assert.Contains("CompareConverter", subjects);
        Assert.Contains("DateTimeOffsetConverter", subjects);
        Assert.Contains("DoubleToIntConverter", subjects);
        Assert.Contains("EnumToBoolConverter", subjects);
        Assert.Contains("EnumToIntConverter", subjects);
        Assert.Contains("ImageResourceConverter", subjects);
        Assert.Contains("IndexToArrayItemConverter", subjects);
        Assert.Contains("IntToBoolConverter", subjects);
        Assert.Contains("InvertedBoolConverter", subjects);
        Assert.Contains("IsEqualConverter", subjects);
        Assert.Contains("IsListNotNullOrEmptyConverter", subjects);
        Assert.Contains("IsListNullOrEmptyConverter", subjects);
        Assert.Contains("IsNotEqualConverter", subjects);
        Assert.Contains("IsNotNullConverter", subjects);
        Assert.Contains("IsNullConverter", subjects);
        Assert.Contains("IsStringNotNullOrEmptyConverter", subjects);
        Assert.Contains("IsStringNullOrEmptyConverter", subjects);
        Assert.Contains("IsStringNotNullOrWhiteSpaceConverter", subjects);
        Assert.Contains("IsStringNullOrWhiteSpaceConverter", subjects);
        Assert.Contains("ItemTappedEventArgsConverter", subjects);
        Assert.Contains("ListToStringConverter", subjects);
        Assert.Contains("MathExpressionConverter", subjects);
        Assert.Contains("MultiConverter", subjects);
        Assert.Contains("MultiMathExpressionConverter", subjects);
        Assert.Contains("SelectedItemEventArgsConverter", subjects);
        Assert.Contains("StateToBooleanConverter", subjects);
        Assert.Contains("StringToListConverter", subjects);
        Assert.Contains("TextCaseConverter", subjects);
        Assert.Contains("VariableMultiValueConverter", subjects);
        Assert.Contains("FileSaver", subjects);
        Assert.Contains("FolderPicker", subjects);
        Assert.Contains("SpeechToText", subjects);
        Assert.Contains("OfflineSpeechToText", subjects);
        Assert.Contains("ColorAnimationExtensions", subjects);
        Assert.Contains("KeyboardExtensions", subjects);
        Assert.Contains("GravatarImageSource", subjects);
        Assert.Contains("AvatarViewBindableProperties", subjects);
        Assert.Contains("AvatarViewBorders", subjects);
        Assert.Contains("AvatarViewColors", subjects);
        Assert.Contains("AvatarViewDayOfWeek", subjects);
        Assert.Contains("AvatarViewImages", subjects);
        Assert.Contains("AvatarViewKeyboard", subjects);
        Assert.Contains("AvatarViewRating", subjects);
        Assert.Contains("AvatarViewShadows", subjects);
        Assert.Contains("AvatarViewShapes", subjects);
        Assert.Contains("AvatarViewSizes", subjects);
        Assert.Contains("StylePopup", subjects);
        Assert.Contains("PopupSizingIssues", subjects);
        Assert.Contains("ShowPopupInOnAppearing", subjects);
        Assert.Contains("Popups", subjects);
        Assert.Contains("PopupPosition", subjects);
        Assert.Contains("AppTheme", subjects);
        Assert.Contains("NavigationBar", subjects);
        Assert.Contains("MediaElement", subjects);
        Assert.Contains("DrawingView", subjects);
        Assert.Contains("CameraView", subjects);
        Assert.Contains("ImageView", subjects);
        Assert.Contains("SemanticOrderView", subjects);
        Assert.Contains("RatingViewXaml", subjects);
        Assert.Contains("ChangeStateWithAnimation", subjects);
        Assert.Contains("EasingCard", subjects);
        Assert.Contains("ControlTemplateHome", subjects);
        Assert.Contains("ControlTemplateCard", subjects);
        Assert.Contains("ControlTemplateChrome", subjects);
        Assert.Contains("AnimationsHome", subjects);
        Assert.Contains("FadeToAsync", subjects);
        Assert.Contains("RotateToAsync", subjects);
        Assert.Contains("ColorTo", subjects);
        Assert.Contains("BugBoard", subjects);
        Assert.Contains("LifeBoard", subjects);
        Assert.Contains("InsertPageBeforeNavStack", subjects);
        Assert.Contains("PushPopNavStack", subjects);
        Assert.Contains("LoginFlowLook", subjects);
        Assert.Contains("PushModalPage", subjects);
        Assert.Contains("VerticalOptionsCenter", subjects);
        Assert.Contains("AutoStarAutoGridRow", subjects);
        Assert.Contains("GridMixedTracks", subjects);
        Assert.Contains("LabelColorResourceName", subjects);
        Assert.Contains("ButtonClickCounter", subjects);
        Assert.Contains("EditorMultiline", subjects);
        Assert.Contains("ImageButtonClickCounter", subjects);
        Assert.Contains("PickerColorItems", subjects);
        Assert.Contains("RadioButtonChoiceLabels", subjects);
        Assert.Contains("SearchBarPropertySearch", subjects);
        Assert.Contains("SliderValueLabel", subjects);
        Assert.Contains("StepperValueLabel", subjects);
        Assert.Contains("SwitchIsToggledLabel", subjects);
        Assert.Contains("CheckBoxIsCheckedLabel", subjects);
        Assert.Contains("DatePickerUnboundFormat", subjects);
        Assert.Contains("TimePickerUnboundFormat", subjects);
        Assert.Contains("ActivityIndicatorRunningSwitch", subjects);
        Assert.Contains("ProgressBarTimerDemo", subjects);
        Assert.Contains("CarouselAnimalCards", subjects);
        Assert.Contains("CollectionViewGridSpan", subjects);
        Assert.Contains("IndicatorCarouselDemo", subjects);
        Assert.Contains("SizedCardZeroPadding", subjects);
        Assert.Contains("BoxViewFilledRectangle", subjects);
        Assert.Contains("DecimalKeypadCommands", subjects);
        Assert.Contains("PersonEntryCommands", subjects);
        Assert.Contains("DeleteEmployeeCommand", subjects);
        Assert.Contains("CardViewExpander", subjects);
        Assert.Contains("SeparatorHairline", subjects);
        Assert.Contains("BoxViewSelfHeight", subjects);
        Assert.Contains("DataTemplateHome", subjects);
        Assert.Contains("DataTemplateLists", subjects);
        Assert.Contains("DataBindingHome", subjects);
        Assert.Contains("HslColorSelector", subjects);
        Assert.Contains("RgbColorSelector", subjects);
        Assert.Contains("NamedSliderRotation", subjects);
        Assert.Contains("ReverseOpacityBinding", subjects);
        Assert.Contains("SwitchBoolConverter", subjects);
        Assert.Contains("BindingNullFallback", subjects);
        Assert.Contains("NamedColorStaticList", subjects);
        Assert.Contains("PageScopedImplicitButton", subjects);
        Assert.Contains("ButtonDisabledChrome", subjects);
        Assert.Contains("ButtonPressedChrome", subjects);
        Assert.Contains("LocalizedResxStrings", subjects);
        Assert.Contains("BorderZeroPadding", subjects);
        Assert.Contains("BorderAsymmetricCorner", subjects);
        Assert.Contains("FlexLayoutColumnCard", subjects);
        Assert.Contains("AbsoluteLayout", subjects);
        Assert.Contains("ModalPageChrome", subjects);
        Assert.Contains("ListViewTwoWaySelectedItem", subjects);
        Assert.Contains("ListViewItemTappedCommand", subjects);
        Assert.Contains("GridOnPlatformRowHeight", subjects);
        Assert.Contains("ConstructorSetsBoolDefault", subjects);
        Assert.Contains("EmptyGridTabUnderline", subjects);
        Assert.Contains("ServiceNameToIconConverter", subjects);
        Assert.Contains("CheckInTimeConverter", subjects);
        Assert.Contains("ShowConfirmBooking", subjects);
        Assert.Contains("MicrochartsGaugeCharts", subjects);
        Assert.Contains("ImageAspectFit", subjects);
        Assert.Contains("FlyoutDetailToolbar", subjects);
        Assert.Contains("DockPanelSpacingZero", subjects);
        Assert.Contains("StaticCollectionXStatic", subjects);
        Assert.Contains("ApplicationItemTemplate", subjects);
        Assert.Contains("ContentViewRoot", subjects);
        Assert.Contains("ShellChromeHub", subjects);
        Assert.Contains("TriggersParity", subjects);
        Assert.Contains("VideoPlayback", subjects);
        Assert.Contains("VideoTransport", subjects);
        Assert.Contains("MediaPickVideo", subjects);
        Assert.Contains("VideoSourceSelection", subjects);
        Assert.Contains("SKCanvasView", subjects);
        Assert.Contains("HorizontalListView", subjects);
        Assert.Contains("BorderlessEntryEffect", subjects);
        Assert.Contains("MultilineButtonEffect", subjects);
        Assert.Contains("TouchEffect", subjects);
        Assert.Contains("XamarinMergedDictionaries", subjects);
        Assert.Contains("MaterialFrame", subjects);
    }

    private static void SeedCatalogFromBundled(string catalogDir)
    {
        foreach (var gap in MauiResolvedGapStore.LoadBundledCatalog())
        {
            var name = string.IsNullOrWhiteSpace(gap.PreferredFileName)
                ? gap.Subject + ".md"
                : Path.GetFileName(gap.PreferredFileName);
            if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                name += ".md";
            File.WriteAllText(Path.Combine(catalogDir, name), gap.Markdown);
        }
    }

    private static void WriteMinimalFixture(string mauiDir, string subject)
    {
        File.WriteAllText(Path.Combine(mauiDir, "App.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>
            </Project>
            """);

        var (pageName, xaml, vm) = subject switch
        {
            "SelectAllOnFocusBehavior" => (
                "SelectAllOnFocusBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SelectAllOnFocusBehaviorPage"
                             x:DataType="local:SelectAllOnFocusBehaviorViewModel">
                    <Entry Placeholder="Select all">
                        <Entry.Behaviors>
                            <mct:SelectAllOnFocusBehavior />
                        </Entry.Behaviors>
                    </Entry>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class SelectAllOnFocusBehaviorViewModel { }\n"),

            "FocusBorderEffect" => (
                "FocusBorderEffectPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:effects="clr-namespace:Test"
                             x:Class="Test.FocusBorderEffectPage"
                             x:DataType="local:FocusBorderEffectViewModel">
                    <Entry Placeholder="Focus border"
                           effects:FocusBorderEffect.BorderColor="#FF0000">
                        <Entry.Effects>
                            <effects:FocusBorderEffect />
                        </Entry.Effects>
                    </Entry>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class FocusBorderEffectViewModel { }\npublic sealed class FocusBorderEffect : Microsoft.Maui.Controls.RoutingEffect { public FocusBorderEffect() : base(\"Test.FocusBorderEffect\") { } public static readonly BindableProperty BorderColorProperty = BindableProperty.CreateAttached(\"BorderColor\", typeof(Color), typeof(FocusBorderEffect), Colors.Red); public static Color GetBorderColor(BindableObject o) => (Color)o.GetValue(BorderColorProperty); public static void SetBorderColor(BindableObject o, Color v) => o.SetValue(BorderColorProperty, v); }\n"),

            "CalculatorGridDisplay" => (
                "CalculatorGridDisplayPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CalculatorGridDisplayPage"
                             x:DataType="local:CalculatorGridDisplayViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <Color x:Key="Light">#b9aaee</Color>
                            <Style TargetType="Button">
                                <Setter Property="TextColor" Value="{StaticResource Light}" />
                                <Setter Property="FontFamily" Value="OpenSansRegular"/>
                                <Setter Property="FontSize" Value="32"/>
                            </Style>
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <Grid Padding="16" RowSpacing="2" ColumnSpacing="2"
                          RowDefinitions="2*,*,*"
                          ColumnDefinitions="*,*,*,*">
                        <Label Text="history" FontSize="22" TextColor="{StaticResource Light}"
                               HorizontalTextAlignment="End" VerticalTextAlignment="Start"
                               Grid.ColumnSpan="4" Grid.Row="0"/>
                        <Label Text="0" FontSize="64" FontAttributes="Bold" TextColor="{StaticResource Light}"
                               HorizontalTextAlignment="End" VerticalTextAlignment="End"
                               Grid.ColumnSpan="4" Grid.Row="0"/>
                        <BoxView BackgroundColor="#E5E5E1" HeightRequest="1"
                                 Grid.Row="0" VerticalOptions="End" Grid.ColumnSpan="4"/>
                        <Button Text="C" Grid.Row="1" Grid.Column="0"/>
                        <Button Text="7" Grid.Row="2" Grid.Column="0"/>
                        <Button Text="÷" Grid.Row="1" Grid.Column="3"/>
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class CalculatorGridDisplayViewModel { }\n"),

            "SetFocusOnEntryCompletedBehavior" => (
                "SetFocusOnEntryCompletedBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SetFocusOnEntryCompletedBehaviorPage"
                             x:DataType="local:SetFocusOnEntryCompletedBehaviorViewModel">
                    <VerticalStackLayout>
                        <Entry x:Name="Entry1"
                               mct:SetFocusOnEntryCompletedBehavior.NextElement="{x:Reference Entry2}"
                               Placeholder="Entry 1"
                               ReturnType="Next" />
                        <Entry x:Name="Entry2" Placeholder="Entry 2" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class SetFocusOnEntryCompletedBehaviorViewModel { }\n"),

            "IconTintColorBehavior" => (
                "IconTintColorBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IconTintColorBehaviorPage"
                             x:DataType="local:IconTintColorBehaviorViewModel">
                    <Grid ColumnDefinitions="*, *, *" RowDefinitions="Auto">
                        <Image Grid.Column="0" Source="shield.png" WidthRequest="56" HeightRequest="56" />
                        <Image Grid.Column="1" Source="shield.png" WidthRequest="56" HeightRequest="56">
                            <Image.Behaviors>
                                <mct:IconTintColorBehavior TintColor="Red" />
                            </Image.Behaviors>
                        </Image>
                        <Image Grid.Column="2" Source="shield.png" WidthRequest="56" HeightRequest="56">
                            <Image.Behaviors>
                                <mct:IconTintColorBehavior TintColor="Green" />
                            </Image.Behaviors>
                        </Image>
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class IconTintColorBehaviorViewModel { }\n"),

            "EmailValidationBehavior" => BehaviorEntryPage(
                "EmailValidationBehavior", "EmailValidationBehavior"),

            "UriValidationBehavior" => BehaviorEntryPage(
                "UriValidationBehavior", "UriValidationBehavior"),

            "UserStoppedTypingBehavior" => BehaviorEntryPage(
                "UserStoppedTypingBehavior", "UserStoppedTypingBehavior"),

            "MaskedBehavior" => BehaviorEntryPage(
                "MaskedBehavior", "MaskedBehavior"),

            "NumericValidationBehavior" => BehaviorEntryPage(
                "NumericValidationBehavior", "NumericValidationBehavior"),

            "MultiValidationBehavior" => BehaviorEntryPage(
                "MultiValidationBehavior", "MultiValidationBehavior"),

            "RequiredStringValidationBehavior" => BehaviorEntryPage(
                "RequiredStringValidationBehavior", "RequiredStringValidationBehavior"),

            "TextValidationBehavior" => BehaviorEntryPage(
                "TextValidationBehavior", "TextValidationBehavior"),

            "StatusBarBehavior" => (
                "StatusBarBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StatusBarBehaviorPage"
                             x:DataType="local:StatusBarBehaviorViewModel">
                    <VerticalStackLayout>
                        <VerticalStackLayout.Behaviors>
                            <mct:StatusBarBehavior />
                        </VerticalStackLayout.Behaviors>
                        <Slider Minimum="0" Maximum="1" Value="{Binding RedSliderValue}" MinimumTrackColor="Red" />
                        <Stepper Minimum="0" Maximum="1" Increment="0.1" Value="{Binding AlphaSliderValue}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class StatusBarBehaviorViewModel {
                    public double RedSliderValue { get; set; } = 0.5;
                    public double AlphaSliderValue { get; set; } = 1;
                }
                """),

            "Slider" => (
                "SliderPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SliderPage"
                             x:DataType="local:SliderViewModel">
                    <Slider Minimum="0" Maximum="1" Value="{Binding Level}" ThumbColor="Blue" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class SliderViewModel { public double Level { get; set; } = 0.5; }\n"),

            "Stepper" => (
                "StepperPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StepperPage"
                             x:DataType="local:StepperViewModel">
                    <Stepper Minimum="0" Maximum="1" Increment="0.1" Value="{Binding Alpha}" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class StepperViewModel { public double Alpha { get; set; } = 1; }\n"),

            "ProgressBar" => (
                "ProgressBarPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ProgressBarPage"
                             x:DataType="local:ProgressBarViewModel">
                    <ProgressBar Progress="{Binding Progress}" ProgressColor="Blue" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class ProgressBarViewModel { public double Progress { get; set; } = 0.25; }\n"),

            "RadioButton" => (
                "RadioButtonPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.RadioButtonPage"
                             x:DataType="local:RadioButtonViewModel">
                    <HorizontalStackLayout Spacing="24">
                        <RadioButton Content="Start" IsChecked="{Binding IsStart}" GroupName="HorizontalLayoutOptions" />
                        <RadioButton Content="Center" IsChecked="{Binding IsCenter}" GroupName="HorizontalLayoutOptions" />
                        <RadioButton Content="End" IsChecked="{Binding IsEnd}" GroupName="HorizontalLayoutOptions" />
                    </HorizontalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class RadioButtonViewModel {
                    public bool IsStart { get; set; } = true;
                    public bool IsCenter { get; set; }
                    public bool IsEnd { get; set; }
                }
                """),

            "TouchBehavior" => (
                "TouchBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.TouchBehaviorPage"
                             x:DataType="local:TouchBehaviorViewModel">
                    <HorizontalStackLayout Padding="20" BackgroundColor="Black">
                        <HorizontalStackLayout.Behaviors>
                            <mct:TouchBehavior
                                Command="{Binding IncreaseTouchCountCommand}"
                                LongPressCommand="{Binding IncreaseLongPressCountCommand}"
                                HoveredBackgroundColor="Gray"
                                HoveredScale="1.2"
                                PressedScale="0.8"
                                DefaultAnimationDuration="250" />
                        </HorizontalStackLayout.Behaviors>
                        <Label Text="TITLE" TextColor="White" />
                    </HorizontalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class TouchBehaviorViewModel {
                    public int TouchCount { get; set; }
                    public int LongPressCount { get; set; }
                }
                """),

            "ImageTouchBehavior" => (
                "ImageTouchBehaviorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ImageTouchBehaviorPage"
                             x:DataType="local:ImageTouchBehaviorViewModel">
                    <Image HeightRequest="100" WidthRequest="100">
                        <Image.Behaviors>
                            <mct:ImageTouchBehavior
                                Command="{Binding IncreaseTouchCountCommand}"
                                DefaultImageSource="button.png"
                                PressedImageSource="button_pressed.png" />
                        </Image.Behaviors>
                    </Image>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class ImageTouchBehaviorViewModel {
                    public int TouchCount { get; set; }
                }
                """),

            "ByteArrayToImageSourceConverter" => (
                "ByteArrayToImageSourceConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ByteArrayToImageSourceConverterPage"
                             x:DataType="local:ByteArrayToImageSourceConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:ByteArrayToImageSourceConverter x:Key="ByteArrayToImageSourceConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="20">
                        <Image HeightRequest="75"
                               Source="{Binding DotNetBotImageByteArray, Converter={StaticResource ByteArrayToImageSourceConverter}}" />
                        <Button Text="Download Image" Command="{Binding DownloadDotNetBotImageCommand}" />
                        <Label Text="{Binding LabelText}" />
                        <ActivityIndicator IsRunning="{Binding IsDownloadingImage}" IsVisible="{Binding IsDownloadingImage}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                using System.Diagnostics;
                using CommunityToolkit.Mvvm.ComponentModel;
                using CommunityToolkit.Mvvm.Input;
                namespace Test;
                public sealed partial class ByteArrayToImageSourceConverterViewModel : ObservableObject
                {
                    [ObservableProperty] public partial bool IsDownloadingImage { get; set; }
                    [ObservableProperty] public partial byte[]? DotNetBotImageByteArray { get; private set; }
                    [ObservableProperty] public partial string LabelText { get; private set; } = "Tap the Download Image Button to download an Image as a byte[]";
                    [RelayCommand]
                    async Task DownloadDotNetBotImage()
                    {
                        IsDownloadingImage = true;
                        try
                        {
                            const string dotnetBotImageUrl = "https://user-images.githubusercontent.com/13558917/137551073-ac8958bf-83e3-4ae3-8623-4db6dce49d02.png";
                            DotNetBotImageByteArray = await new HttpClient().GetByteArrayAsync(dotnetBotImageUrl);
                            LabelText = "The above image was downloaded as a byte[]";
                        }
                        catch (Exception e)
                        {
                            Trace.TraceError(e.Message);
                        }
                        finally
                        {
                            IsDownloadingImage = false;
                        }
                    }
                }
                """),

            "ColorsConverter" => (
                "ColorsConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ColorsConverterPage"
                             x:DataType="local:ColorsConverterViewModel">
                    <ScrollView>
                        <VerticalStackLayout Spacing="10">
                            <Picker x:Name="Picker" SelectedIndexChanged="HandleSelectedIndexChanged" />
                            <BoxView x:Name="BoxView" HeightRequest="100" BackgroundColor="White" />
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class ColorsConverterViewModel { }\n"),

            "CompareConverter" => (
                "CompareConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CompareConverterPage"
                             x:DataType="local:CompareConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <x:Double x:Key="ComparingValue">5.0</x:Double>
                            <local:CompareDoubleToColorConverter
                                x:Key="isLargerThanOneConverter"
                                ComparingValue="5"
                                ComparisonOperator="Greater"
                                FalseObject="PaleVioletRed"
                                TrueObject="LightGreen" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="20">
                        <Slider Maximum="10" Minimum="0" Value="{Binding SliderValue, Mode=TwoWay}" />
                        <Label BackgroundColor="{Binding SliderValue, Converter={StaticResource isLargerThanOneConverter}}"
                               Text="The background of this label will be green if the value of the slider is greater than 50%, and red otherwise."
                               TextColor="Black" />
                        <Label Text="{Binding SliderValue, Converter={mct:CompareConverter ComparingValue={StaticResource ComparingValue}, ComparisonOperator=GreaterOrEqual}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class CompareConverterViewModel {
                    public double SliderValue { get; set; } = 0.5;
                }
                public class CompareDoubleToColorConverter { }
                """),

            "DateTimeOffsetConverter" => (
                "DateTimeOffsetConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DateTimeOffsetConverterPage"
                             x:DataType="local:DateTimeOffsetConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:DateTimeOffsetConverter x:Key="DateTimeOffsetConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Label Text="The DatePicker below is bound to a Property of type DateTimeOffset." />
                        <DatePicker Date="{Binding TheDate, Converter={StaticResource DateTimeOffsetConverter}}" />
                        <Label Text="{Binding TheDate}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class DateTimeOffsetConverterViewModel {
                    public System.DateTimeOffset TheDate { get; set; } = System.DateTimeOffset.Now;
                }
                """),

            "DoubleToIntConverter" => (
                "DoubleToIntConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DoubleToIntConverterPage"
                             x:DataType="local:DoubleToIntConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:DoubleToIntConverter x:Key="DoubleToIntConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Label Text="Please enter a decimal Number" />
                        <Entry Placeholder="Example 2.3" Text="{Binding Input}" />
                        <Label Text="{Binding Path=Input, Converter={StaticResource DoubleToIntConverter}, ConverterParameter=1}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class DoubleToIntConverterViewModel {
                    public double Input { get; set; }
                }
                """),

            "EnumToBoolConverter" => (
                "EnumToBoolConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             xmlns:vm="clr-namespace:Test"
                             x:Class="Test.EnumToBoolConverterPage"
                             x:DataType="local:EnumToBoolConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:EnumToBoolConverter x:Key="MobileConverter">
                                <mct:EnumToBoolConverter.TrueValues>
                                    <vm:MyDevicePlatform>Android</vm:MyDevicePlatform>
                                    <vm:MyDevicePlatform>iOS</vm:MyDevicePlatform>
                                </mct:EnumToBoolConverter.TrueValues>
                            </mct:EnumToBoolConverter>
                            <mct:EnumToBoolConverter x:Key="DesktopConverter">
                                <mct:EnumToBoolConverter.TrueValues>
                                    <vm:MyDevicePlatform>MacCatalyst</vm:MyDevicePlatform>
                                    <vm:MyDevicePlatform>WinUI</vm:MyDevicePlatform>
                                </mct:EnumToBoolConverter.TrueValues>
                            </mct:EnumToBoolConverter>
                            <mct:EnumToBoolConverter x:Key="PlatformConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="12">
                        <Picker ItemsSource="{Binding Platforms}" SelectedItem="{Binding SelectedPlatform}" />
                        <Label IsVisible="{Binding SelectedPlatform, Converter={StaticResource MobileConverter}}" Text="This text is visible when the Picker value is Android or iOS." />
                        <Label IsVisible="{Binding SelectedPlatform, Converter={StaticResource DesktopConverter}}" Text="This text is visible when the Picker value is MacCatalyst or WinUI." />
                        <Label IsVisible="{Binding SelectedPlatform, Converter={StaticResource PlatformConverter}, ConverterParameter={x:Static vm:MyDevicePlatform.WinUI}}" Text="This text is visible when the Picker value is WinUI." />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public enum MyDevicePlatform { Android, iOS, MacCatalyst, WinUI }
                public partial class EnumToBoolConverterViewModel {
                    public MyDevicePlatform SelectedPlatform { get; set; } = MyDevicePlatform.MacCatalyst;
                    public System.Collections.Generic.IReadOnlyCollection<MyDevicePlatform> Platforms { get; } =
                        (MyDevicePlatform[])System.Enum.GetValues(typeof(MyDevicePlatform));
                }
                """),

            "EnumToIntConverter" => (
                "EnumToIntConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             xmlns:vm="clr-namespace:Test"
                             x:Class="Test.EnumToIntConverterPage"
                             x:DataType="local:EnumToIntConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:EnumToIntConverter x:Key="EnumToIntConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Picker ItemsSource="{Binding AllStates}" SelectedIndex="{Binding SelectedState, Converter={StaticResource EnumToIntConverter}, ConverterParameter={x:Type vm:IssueState}}" />
                        <Label Text="{Binding Path=SelectedState, Converter={StaticResource EnumToIntConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public enum IssueState { None = 0, New = 1, Open = 2, Waiting = 3, Developing = 4, WantFix = 5, Rejected = 6, Resolved = 7 }
                public partial class EnumToIntConverterViewModel {
                    public IssueState SelectedState { get; set; } = IssueState.None;
                    public System.Collections.Generic.IReadOnlyList<string> AllStates { get; } =
                        (string[])System.Enum.GetNames(typeof(IssueState));
                }
                """),

            "ImageResourceConverter" => (
                "ImageResourceConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ImageResourceConverterPage"
                             x:DataType="local:ImageResourceConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:ImageResourceConverter x:Key="ImageResourceConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Image Source="{Binding XamarinImageResource, Converter={StaticResource ImageResourceConverter}}" WidthRequest="150" HeightRequest="150" />
                        <Image Source="{Binding MauiImageResource, Converter={StaticResource ImageResourceConverter}}" WidthRequest="150" HeightRequest="150" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class ImageResourceConverterViewModel {
                    public string XamarinImageResource { get; } = "CommunityToolkit.Maui.Sample.Resources.Embedded.XCT.png";
                    public string MauiImageResource { get; } = "CommunityToolkit.Maui.Sample.Resources.Embedded.MCT.png";
                }
                """),

            "IndexToArrayItemConverter" => (
                "IndexToArrayItemConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IndexToArrayItemConverterPage"
                             x:DataType="local:IndexToArrayItemConverterViewModel">
                    <ContentPage.Resources>
                        <mct:IndexToArrayItemConverter x:Key="IndexToArrayItemConverter" />
                        <x:Array x:Key="StringArray" Type="{x:Type x:String}">
                            <x:String>Value 0</x:String>
                            <x:String>Value 1</x:String>
                            <x:String>Value 2</x:String>
                            <x:String>Value 3</x:String>
                            <x:String>Value 4</x:String>
                            <x:String>Value 5</x:String>
                            <x:String>Value 6</x:String>
                            <x:String>Value 7</x:String>
                        </x:Array>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Stepper Minimum="0" Maximum="7" Value="{Binding SelectedIndex}" Increment="1" />
                        <Label Text="{Binding SelectedIndex, StringFormat='Selected index: {0}'}" />
                        <CollectionView
                            SelectionMode="Single"
                            SelectedItem="{Binding SelectedIndex, Converter={StaticResource IndexToArrayItemConverter}, ConverterParameter={StaticResource StringArray}, Mode=TwoWay}"
                            ItemsSource="{StaticResource StringArray}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IndexToArrayItemConverterViewModel {
                    public int SelectedIndex { get; set; }
                }
                """),

            "IntToBoolConverter" => (
                "IntToBoolConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IntToBoolConverterPage"
                             x:DataType="local:IntToBoolConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IntToBoolConverter x:Key="IntToBoolConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Entry Placeholder="0 for false other for true" Text="{Binding Number}" />
                        <Label Text="{Binding Path=Number, Converter={StaticResource IntToBoolConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IntToBoolConverterViewModel {
                    public int Number { get; set; }
                }
                """),

            "InvertedBoolConverter" => (
                "InvertedBoolConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.InvertedBoolConverterPage"
                             x:DataType="local:InvertedBoolConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:InvertedBoolConverter x:Key="InvertedBoolConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Switch IsToggled="{Binding IsToggled, Mode=OneWayToSource}" />
                        <Switch IsToggled="{Binding IsToggled, Mode=OneWay, Converter={StaticResource InvertedBoolConverter}}" IsEnabled="False" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class InvertedBoolConverterViewModel {
                    public bool IsToggled { get; set; }
                }
                """),

            "IsEqualConverter" => (
                "IsEqualConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsEqualConverterPage"
                             x:DataType="local:IsEqualConverterViewModel">
                    <ContentPage.Resources>
                        <x:String x:Key="MAUI">MAUI</x:String>
                        <mct:IsEqualConverter x:Key="IsEqualConverter" />
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="10">
                        <Entry Text="{Binding InputValue}" />
                        <Label Text="Does the entry text equal &quot;MAUI&quot;?" />
                        <Label FontSize="24" Text="Yes, it does!" TextColor="Green">
                            <Label.Triggers>
                                <DataTrigger TargetType="Label"
                                    Binding="{Binding InputValue, Converter={StaticResource IsEqualConverter}, ConverterParameter={StaticResource MAUI}}"
                                    Value="False">
                                    <Setter Property="Text" Value="No, it doesn't" />
                                    <Setter Property="TextColor" Value="Red" />
                                </DataTrigger>
                            </Label.Triggers>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsEqualConverterViewModel {
                    public string InputValue { get; set; } = "";
                }
                """),

            "IsListNotNullOrEmptyConverter" => (
                "IsListNotNullOrEmptyConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsListNotNullOrEmptyConverterPage"
                             x:DataType="local:IsListNotNullOrEmptyConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsListNotNullOrEmptyConverter x:Key="IsListNotNullOrEmptyConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Label Text="The label below is True when the list is not null and not empty" />
                        <Label Text="{Binding StringItemSource, Converter={StaticResource IsListNotNullOrEmptyConverter}}" FontAttributes="Bold" TextColor="Red" />
                        <Button Text="Clear List" Command="{Binding ClearCollectionCommand}" />
                        <CollectionView ItemsSource="{Binding StringItemSource}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                public partial class IsListNotNullOrEmptyConverterViewModel {
                    public ObservableCollection<string> StringItemSource { get; } = new() { "Item 0", "Item 1", "Item 2", "Item 3", "Item 4", "Item 5" };
                    public ICommand ClearCollectionCommand { get; }
                    public IsListNotNullOrEmptyConverterViewModel() {
                        ClearCollectionCommand = new Command(ClearCollection);
                    }
                    void ClearCollection() { StringItemSource.Clear(); }
                }
                """),

            "IsListNullOrEmptyConverter" => (
                "IsListNullOrEmptyConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsListNullOrEmptyConverterPage"
                             x:DataType="local:IsListNullOrEmptyConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsListNullOrEmptyConverter x:Key="IsListNullOrEmptyConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Label Text="The label below is True when the list is null or empty" />
                        <Label Text="{Binding StringItemSource, Converter={StaticResource IsListNullOrEmptyConverter}}" FontAttributes="Bold" TextColor="Red" />
                        <Button Text="Clear List" Command="{Binding ClearCollectionCommand}" />
                        <CollectionView ItemsSource="{Binding StringItemSource}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                public partial class IsListNullOrEmptyConverterViewModel {
                    public ObservableCollection<string> StringItemSource { get; } = new() { "Item 0", "Item 1", "Item 2", "Item 3", "Item 4", "Item 5" };
                    public ICommand ClearCollectionCommand { get; }
                    public IsListNullOrEmptyConverterViewModel() {
                        ClearCollectionCommand = new Command(ClearCollection);
                    }
                    void ClearCollection() { StringItemSource.Clear(); }
                }
                """),

            "IsNotEqualConverter" => (
                "IsNotEqualConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsNotEqualConverterPage"
                             x:DataType="local:IsNotEqualConverterViewModel">
                    <ContentPage.Resources>
                        <x:String x:Key="MAUI">MAUI</x:String>
                        <mct:IsNotEqualConverter x:Key="IsNotEqualConverter" />
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="10">
                        <Entry Text="{Binding InputValue}" />
                        <Label Text="Does the entry text not equal &quot;MAUI&quot;?" />
                        <Label FontSize="24" Text="No, it does not" TextColor="Red">
                            <Label.Triggers>
                                <DataTrigger TargetType="Label"
                                    Binding="{Binding InputValue, Converter={StaticResource IsNotEqualConverter}, ConverterParameter={StaticResource MAUI}}"
                                    Value="true">
                                    <Setter Property="Text" Value="Yes, it does!" />
                                    <Setter Property="TextColor" Value="Green" />
                                </DataTrigger>
                            </Label.Triggers>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsNotEqualConverterViewModel {
                    public string InputValue { get; set; } = "";
                }
                """),

            "IsNotNullConverter" => (
                "IsNotNullConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsNotNullConverterPage"
                             x:DataType="local:IsNotNullConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsNotNullConverter x:Key="IsNotNullConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="8">
                        <Label Text="Is Default Value Not Null?" />
                        <Label Text="{Binding IntCheck, Converter={StaticResource IsNotNullConverter}}" />
                        <Label Text="{Binding ListCheck, Converter={StaticResource IsNotNullConverter}}" />
                        <Label Text="{Binding StringCheck, Converter={StaticResource IsNotNullConverter}}" />
                        <Label Text="{Binding ObjectCheck, Converter={StaticResource IsNotNullConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsNotNullConverterViewModel {
                    public int IntCheck { get; set; }
                    public System.Collections.Generic.List<string>? ListCheck { get; set; }
                    public string? StringCheck { get; set; }
                    public object? ObjectCheck { get; set; }
                }
                """),

            "IsNullConverter" => (
                "IsNullConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsNullConverterPage"
                             x:DataType="local:IsNullConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsNullConverter x:Key="IsNullConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="8">
                        <Label Text="Is Default Value Null?" />
                        <Label Text="{Binding IntCheck, Converter={StaticResource IsNullConverter}}" />
                        <Label Text="{Binding ListCheck, Converter={StaticResource IsNullConverter}}" />
                        <Label Text="{Binding StringCheck, Converter={StaticResource IsNullConverter}}" />
                        <Label Text="{Binding ObjectCheck, Converter={StaticResource IsNullConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsNullConverterViewModel {
                    public int IntCheck { get; set; }
                    public System.Collections.Generic.List<string>? ListCheck { get; set; }
                    public string? StringCheck { get; set; }
                    public object? ObjectCheck { get; set; }
                }
                """),

            "IsStringNotNullOrEmptyConverter" => (
                "IsStringNotNullOrEmptyConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsStringNotNullOrEmptyConverterPage"
                             x:DataType="local:IsStringNotNullOrEmptyConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsStringNotNullOrEmptyConverter x:Key="IsStringNotNullOrEmptyConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="16">
                        <Label Text="The converter's result can also be bound to a nullable bool (bool?). This label shows only while the result is true."
                               IsVisible="{Binding LabelText, Converter={StaticResource IsStringNotNullOrEmptyConverter}}" />
                        <Entry Text="{Binding LabelText, Mode=OneWayToSource}" />
                        <Label Text="{Binding LabelText, Converter={StaticResource IsStringNotNullOrEmptyConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsStringNotNullOrEmptyConverterViewModel {
                    public string LabelText { get; set; } = "";
                }
                """),

            "IsStringNullOrEmptyConverter" => (
                "IsStringNullOrEmptyConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsStringNullOrEmptyConverterPage"
                             x:DataType="local:IsStringNullOrEmptyConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsStringNullOrEmptyConverter x:Key="IsStringNullOrEmptyConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="16">
                        <Label Text="The converter's result can also be bound to a nullable bool (bool?). This label shows only while the result is true."
                               IsVisible="{Binding LabelText, Converter={StaticResource IsStringNullOrEmptyConverter}}" />
                        <Entry Text="{Binding LabelText, Mode=OneWayToSource}" />
                        <Label Text="{Binding LabelText, Converter={StaticResource IsStringNullOrEmptyConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsStringNullOrEmptyConverterViewModel {
                    public string LabelText { get; set; } = "";
                }
                """),

            "IsStringNotNullOrWhiteSpaceConverter" => (
                "IsStringNotNullOrWhiteSpaceConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsStringNotNullOrWhiteSpaceConverterPage"
                             x:DataType="local:IsStringNotNullOrWhiteSpaceConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsStringNotNullOrWhiteSpaceConverter x:Key="IsStringNotNullOrWhiteSpaceConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="16">
                        <Entry Text="{Binding LabelText, Mode=OneWayToSource}" />
                        <Label Text="{Binding LabelText, Converter={StaticResource IsStringNotNullOrWhiteSpaceConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsStringNotNullOrWhiteSpaceConverterViewModel {
                    public string LabelText { get; set; } = "";
                }
                """),

            "IsStringNullOrWhiteSpaceConverter" => (
                "IsStringNullOrWhiteSpaceConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.IsStringNullOrWhiteSpaceConverterPage"
                             x:DataType="local:IsStringNullOrWhiteSpaceConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:IsStringNullOrWhiteSpaceConverter x:Key="IsStringNullOrWhiteSpaceConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="16">
                        <Entry Text="{Binding LabelText, Mode=OneWayToSource}" />
                        <Label Text="{Binding LabelText, Converter={StaticResource IsStringNullOrWhiteSpaceConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class IsStringNullOrWhiteSpaceConverterViewModel {
                    public string LabelText { get; set; } = "";
                }
                """),

            "ItemTappedEventArgsConverter" => (
                "ItemTappedEventArgsConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ItemTappedEventArgsConverterPage"
                             x:DataType="local:ItemTappedEventArgsConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:ItemTappedEventArgsConverter x:Key="ItemTappedEventArgsConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10">
                        <ListView ItemsSource="{Binding Items}" SelectedItem="{Binding ItemSelected, Mode=TwoWay}">
                            <ListView.Behaviors>
                                <mct:EventToCommandBehavior
                                    EventName="ItemTapped"
                                    Command="{Binding ItemTappedCommand}"
                                    EventArgsConverter="{StaticResource ItemTappedEventArgsConverter}" />
                            </ListView.Behaviors>
                        </ListView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                using System.Threading.Tasks;
                using CommunityToolkit.Mvvm.Input;
                public record Person(int Id, string Name);
                public partial class ItemTappedEventArgsConverterViewModel {
                    public Person? ItemSelected { get; set; }
                    public IReadOnlyList<Person> Items { get; } = new List<Person> {
                        new Person(1, "John Doe"),
                        new Person(2, "Jane Doe"),
                        new Person(3, "Joe Doe")
                    };
                    [RelayCommand]
                    async Task ItemTapped(Person? person) {
                        ItemSelected = null;
                        await Microsoft.Maui.Controls.Application.Current.MainPage.DisplayAlertAsync("Item Tapped", person.Name, "Ok");
                    }
                }
                """),

            "ListToStringConverter" => (
                "ListToStringConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ListToStringConverterPage"
                             x:DataType="local:ListToStringConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:ListToStringConverter x:Key="ListToStringConverter" Separator=" " />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="16">
                        <Label Text="Output:" />
                        <Label Text="{Binding ItemSource, Converter={StaticResource ListToStringConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                public partial class ListToStringConverterViewModel {
                    public IReadOnlyList<string> ItemSource { get; } = new List<string> {
                        "This", "Is", "The", "ListToStringConverter"
                    };
                }
                """),

            "MathExpressionConverter" => (
                "MathExpressionConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MathExpressionConverterPage"
                             x:DataType="local:MathExpressionConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:MathExpressionConverter x:Key="MathExpressionConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="20" Spacing="20">
                        <Label Text="{Binding SliderValue}" />
                        <Stepper Value="{Binding SliderValue}" Minimum="1" Maximum="100" Increment="1" />
                        <Label>
                            <Label.FormattedText>
                                <FormattedString>
                                    <Span Text="Divided by 2 equals: " />
                                    <Span Text="{Binding SliderValue, Converter={StaticResource MathExpressionConverter}, ConverterParameter='x/2'}" />
                                </FormattedString>
                            </Label.FormattedText>
                        </Label>
                        <Label>
                            <Label.FormattedText>
                                <FormattedString>
                                    <Span Text="Multiplied by 5 equals: " />
                                    <Span Text="{Binding SliderValue, Converter={StaticResource MathExpressionConverter}, ConverterParameter='x*5'}" />
                                </FormattedString>
                            </Label.FormattedText>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MathExpressionConverterViewModel {
                    public double SliderValue { get; set; } = 50;
                }
                """),

            "MultiConverter" => (
                "MultiConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MultiConverterPage"
                             x:DataType="local:MultiConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:MultiConverter x:Key="MyMultiConverter" />
                            <mct:MultiConverter x:Key="MyUpperCaseConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="20" Spacing="20">
                        <Entry Text="{Binding EnteredName}" />
                        <Label Text="{Binding EnteredName, Converter={StaticResource MyUpperCaseConverter}, ConverterParameter={StaticResource UpperCaseParams}}" />
                        <Label Text="{Binding EnteredName, Converter={StaticResource MyMultiConverter}, ConverterParameter={StaticResource MultiParams}}" />
                        <Button Text="This button does nothing." IsEnabled="False" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MultiConverterViewModel {
                    public string EnteredName { get; set; } = "Steven";
                }
                """),

            "MultiMathExpressionConverter" => (
                "MultiMathExpressionConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MultiMathExpressionConverterPage"
                             x:DataType="local:MultiMathExpressionConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:MultiMathExpressionConverter x:Key="MultiMathExpressionConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="20" Spacing="40">
                        <Entry Text="{Binding X0}" />
                        <Entry Text="{Binding X1}" />
                        <Entry Text="{Binding X2}" />
                        <Label>
                            <Label.Text>
                                <MultiBinding Converter="{StaticResource MultiMathExpressionConverter}" ConverterParameter="x0 + x1 + x2">
                                    <Binding Path="X0" Mode="OneWay" />
                                    <Binding Path="X1" Mode="OneWay" />
                                    <Binding Path="X2" Mode="OneWay" />
                                </MultiBinding>
                            </Label.Text>
                        </Label>
                        <Label Text="Valid: Value greater than or equal to 60" TextColor="Green">
                            <Label.Triggers>
                                <DataTrigger TargetType="Label" Value="False">
                                    <DataTrigger.Binding>
                                        <MultiBinding Converter="{StaticResource MultiMathExpressionConverter}" ConverterParameter="x0 + x1 + x2 &gt;= 60">
                                            <Binding Path="X0" Mode="OneWay" />
                                            <Binding Path="X1" Mode="OneWay" />
                                            <Binding Path="X2" Mode="OneWay" />
                                        </MultiBinding>
                                    </DataTrigger.Binding>
                                    <Setter Property="Text" Value="Error: Value not greater than or equal to 60" />
                                    <Setter Property="TextColor" Value="Red" />
                                </DataTrigger>
                            </Label.Triggers>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MultiMathExpressionConverterViewModel {
                    public double X0 { get; set; } = 10;
                    public double X1 { get; set; } = 20;
                    public double X2 { get; set; } = 30;
                }
                """),

            "SelectedItemEventArgsConverter" => (
                "SelectedItemEventArgsConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SelectedItemEventArgsConverterPage"
                             x:DataType="local:SelectedItemEventArgsConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:SelectedItemEventArgsConverter x:Key="SelectedItemEventArgsConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10">
                        <Label Text="{Binding LabelText}" />
                        <ListView ItemsSource="{Binding StringItemSource}" SelectedItem="{Binding ItemSelected, Mode=TwoWay}">
                            <ListView.Behaviors>
                                <mct:EventToCommandBehavior
                                    EventName="ItemSelected"
                                    Command="{Binding HandleItemSelectedCommand}"
                                    EventArgsConverter="{StaticResource SelectedItemEventArgsConverter}" />
                            </ListView.Behaviors>
                        </ListView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                using CommunityToolkit.Mvvm.Input;
                public partial class SelectedItemEventArgsConverterViewModel {
                    public string? ItemSelected { get; set; }
                    public string LabelText { get; set; } = "This label will display the selected item";
                    public IReadOnlyList<string> StringItemSource { get; } = new List<string> {
                        "Item 0", "Item 1", "Item 2", "Item 3", "Item 4", "Item 5"
                    };
                    [RelayCommand]
                    void HandleItemSelected(string? text) {
                        if (text is not null) {
                            LabelText = text + " has been selected";
                            ItemSelected = null;
                        }
                    }
                }
                """),

            "StateToBooleanConverter" => (
                "StateToBooleanConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StateToBooleanConverterPage"
                             x:DataType="local:StateToBooleanConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:StateToBooleanConverter x:Key="StateToBooleanConverter" StateToCompare="Success" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="12">
                        <Button Command="{Binding ChangeLayoutCommand}" Text="Change LayoutState" />
                        <Label Text="{Binding LayoutState, Converter={StaticResource StateToBooleanConverter}, StringFormat='The supplied value of LayoutState is Success: {0}'}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Maui.Converters;
                using CommunityToolkit.Mvvm.Input;
                public partial class StateToBooleanConverterViewModel {
                    public LayoutState LayoutState { get; set; } = LayoutState.None;
                    [RelayCommand]
                    public void ChangeLayout() {
                        LayoutState = LayoutState switch {
                            LayoutState.None => LayoutState.Success,
                            _ => LayoutState.None
                        };
                    }
                }
                """),

            "StringToListConverter" => (
                "StringToListConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StringToListConverterPage"
                             x:DataType="local:StringToListConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:StringToListConverter x:Key="StringToListConverter" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="8">
                        <Entry Text="{Binding LabelText, Mode=TwoWay}" Placeholder="Enter some text separated by ',' or '.' or ';'" />
                        <CollectionView ItemsSource="{Binding LabelText, Mode=OneWay, Converter={StaticResource StringToListConverter}}">
                            <CollectionView.ItemTemplate>
                                <DataTemplate x:DataType="x:String">
                                    <Label Text="{Binding .}" />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                        </CollectionView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class StringToListConverterViewModel {
                    public string LabelText { get; set; } = "Item 1,Item 2,Item 3";
                }
                """),

            "TextCaseConverter" => (
                "TextCaseConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.TextCaseConverterPage"
                             x:DataType="local:TextCaseConverterViewModel">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <mct:TextCaseConverter x:Key="TextCaseConverter" Type="Upper" />
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Padding="10,10" Spacing="10">
                        <Entry Placeholder="Enter text here" Text="{Binding Input}" />
                        <Label Text="{Binding Input, Mode=OneWay, Converter={StaticResource TextCaseConverter}}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class TextCaseConverterViewModel {
                    public string Input { get; set; } = "";
                }
                """),

            "VariableMultiValueConverter" => (
                "VariableMultiValueConverterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.VariableMultiValueConverterPage"
                             x:DataType="local:VariableMultiValueConverterViewModel">
                    <ContentPage.Resources>
                        <mct:VariableMultiValueConverter x:Key="AllTrueConverter" ConditionType="All" />
                        <mct:VariableMultiValueConverter x:Key="AnyTrueConverter" ConditionType="Any" />
                        <mct:VariableMultiValueConverter x:Key="GreaterThanConverter" ConditionType="GreaterThan" Count="2" />
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="4">
                        <BoxView BackgroundColor="Red" HeightRequest="40" WidthRequest="40">
                            <BoxView.Triggers>
                                <DataTrigger TargetType="BoxView" Value="true">
                                    <DataTrigger.Binding>
                                        <MultiBinding Converter="{StaticResource AllTrueConverter}">
                                            <Binding Path="IsAllGroupSwitch1On" />
                                            <Binding Path="IsAllGroupSwitch2On" />
                                        </MultiBinding>
                                    </DataTrigger.Binding>
                                    <Setter Property="BackgroundColor" Value="Green" />
                                </DataTrigger>
                            </BoxView.Triggers>
                        </BoxView>
                        <Label>
                            <Label.Text>
                                <MultiBinding Converter="{StaticResource AllTrueConverter}">
                                    <Binding Path="IsAllGroupSwitch1On" />
                                    <Binding Path="IsAllGroupSwitch2On" />
                                </MultiBinding>
                            </Label.Text>
                        </Label>
                        <Switch IsToggled="{Binding IsAllGroupSwitch1On, Mode=TwoWay}" />
                        <Switch IsToggled="{Binding IsAllGroupSwitch2On, Mode=TwoWay}" />
                        <Label>
                            <Label.Text>
                                <MultiBinding Converter="{StaticResource AnyTrueConverter}">
                                    <Binding Path="IsAnyGroupSwitch1On" />
                                    <Binding Path="IsAnyGroupSwitch2On" />
                                </MultiBinding>
                            </Label.Text>
                        </Label>
                        <Switch IsToggled="{Binding IsAnyGroupSwitch1On, Mode=TwoWay}" />
                        <Label>
                            <Label.Text>
                                <MultiBinding Converter="{StaticResource GreaterThanConverter}">
                                    <Binding Path="IsGreaterThanGroupSwitch1On" />
                                    <Binding Path="IsGreaterThanGroupSwitch2On" />
                                    <Binding Path="IsGreaterThanGroupSwitch3On" />
                                </MultiBinding>
                            </Label.Text>
                        </Label>
                        <Switch IsToggled="{Binding IsGreaterThanGroupSwitch1On, Mode=TwoWay}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class VariableMultiValueConverterViewModel {
                    public bool IsAllGroupSwitch1On { get; set; }
                    public bool IsAllGroupSwitch2On { get; set; }
                    public bool IsAnyGroupSwitch1On { get; set; }
                    public bool IsAnyGroupSwitch2On { get; set; }
                    public bool IsGreaterThanGroupSwitch1On { get; set; }
                    public bool IsGreaterThanGroupSwitch2On { get; set; }
                    public bool IsGreaterThanGroupSwitch3On { get; set; }
                }
                """),

            "FileSaver" => (
                "FileSaverPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.FileSaverPage"
                             x:DataType="local:FileSaverViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="FileSaver allows selecting target folder and saving files to the file system" />
                        <Button Command="{Binding SaveFileCommand}" Text="Save using FileSaver from DI Container" />
                        <Button Command="{Binding SaveFileStaticCommand}" Text="Save using static FileSaver" />
                        <Button Command="{Binding SaveFileInstanceCommand}" Text="Save using new instance of FileSaver" />
                        <ProgressBar Progress="{Binding Progress}" />
                        <Label Text="{Binding Status}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class FileSaverViewModel {
                    public double Progress { get; set; }
                    public string Status { get; set; } = "";
                    public bool PermissionsGranted { get; set; } = true;
                    [RelayCommand] void SaveFile() { Status = "File is saved: ~/Documents/test.txt"; Progress = 1.0; }
                    [RelayCommand] void SaveFileStatic() { Status = "File is saved: DCIM/test.txt"; Progress = 1.0; }
                    [RelayCommand] void SaveFileInstance() { Status = "File is saved: ~/Downloads/toolkit.txt"; Progress = 1.0; }
                }
                """),

            "FolderPicker" => (
                "FolderPickerPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.FolderPickerPage"
                             x:DataType="local:FolderPickerViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="FolderPicker allows you to pick a folder from the device" />
                        <Button Command="{Binding PickFolderCommand}" Text="Pick Folder using FolderPicker from DI Container" />
                        <Button Command="{Binding PickFolderStaticCommand}" Text="Pick Folder using static FolderPicker" />
                        <Button Command="{Binding PickFolderInstanceCommand}" Text="Pick Folder using new instance of FolderPicker" />
                        <Label Text="{Binding Status}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Maui.Storage;
                using CommunityToolkit.Mvvm.Input;
                public partial class FolderPickerViewModel {
                    public string Status { get; set; } = "";
                    public string PickedFolder { get; set; } = "";
                    public bool PermissionsGranted { get; set; } = true;
                    [RelayCommand] async Task PickFolder(CancellationToken cancellationToken)
                    {
                        var initialFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        var folderPickerResult = await FolderPicker.Default.PickAsync(initialFolder, cancellationToken);
                    }
                    [RelayCommand] async Task PickFolderStatic(CancellationToken cancellationToken)
                    {
                        var folderResult = await FolderPicker.PickAsync("DCIM", cancellationToken);
                    }
                    [RelayCommand] async Task PickFolderInstance(CancellationToken cancellationToken)
                    {
                        var folderPickerInstance = new FolderPickerImplementation();
                        var folderPickerResult = await folderPickerInstance.PickAsync(cancellationToken);
                    }
                }
                """),

            "SpeechToText" => (
                "SpeechToTextPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SpeechToTextPage"
                             x:DataType="local:SpeechToTextViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="SpeechToText allows the user to convert speech to text in real time" />
                        <Label Text="{Binding RecognitionText}" />
                        <Button Text="Play" Command="{Binding PlayCommand}" />
                        <Button Text="StartListenAsync" Command="{Binding StartListenCommand}" />
                        <Button Text="StopListenAsync" Command="{Binding StopListenCommand}" />
                        <Button Text="StopListenAsync with a canceled token" Command="{Binding StopListenWithCanceledTokenCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Maui.Media;
                using CommunityToolkit.Mvvm.Input;
                public partial class SpeechToTextViewModel {
                    public string RecognitionText { get; set; } = "Welcome";
                    public string Status { get; set; } = "";
                    public string State { get; set; } = "";
                    [RelayCommand] async Task StartListen(CancellationToken cancellationToken)
                    {
                        await SpeechToText.Default.StartListenAsync(new SpeechToTextOptions(), cancellationToken);
                    }
                    [RelayCommand] async Task StopListen(CancellationToken cancellationToken)
                    {
                        await SpeechToText.Default.StopListenAsync(cancellationToken);
                    }
                    [RelayCommand] async Task StopListenWithCanceledToken(CancellationToken cancellationToken)
                    {
                        using var canceledTokenSource = new CancellationTokenSource();
                        await canceledTokenSource.CancelAsync();
                        await SpeechToText.Default.StopListenAsync(canceledTokenSource.Token);
                    }
                    [RelayCommand] async Task Play(CancellationToken cancellationToken)
                    {
                        await TextToSpeech.Default.SpeakAsync(RecognitionText, cancelToken: cancellationToken);
                    }
                }
                """),

            "OfflineSpeechToText" => (
                "OfflineSpeechToTextPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.OfflineSpeechToTextPage"
                             x:DataType="local:OfflineSpeechToTextViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="OfflineSpeechToText allows the user to convert speech to text in real time in offline." />
                        <Label Text="{Binding RecognitionText}" />
                        <Button Text="StartListenAsync" Command="{Binding StartListenCommand}" />
                        <Button Text="StopListenAsync" Command="{Binding StopListenCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Maui.Media;
                using CommunityToolkit.Mvvm.Input;
                public partial class OfflineSpeechToTextViewModel {
                    public string RecognitionText { get; set; } = "Welcome";
                    public string Status { get; set; } = "";
                    public string State { get; set; } = "";
                    [RelayCommand] async Task StartListen(CancellationToken cancellationToken)
                    {
                        await OfflineSpeechToText.Default.StartListenAsync(new SpeechToTextOptions(), cancellationToken);
                    }
                    [RelayCommand] async Task StopListen(CancellationToken cancellationToken)
                    {
                        await OfflineSpeechToText.Default.StopListenAsync(cancellationToken);
                    }
                }
                """),

            "ColorAnimationExtensions" => (
                "ColorAnimationExtensionsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ColorAnimationExtensionsPage"
                             x:DataType="local:ColorAnimationExtensionsViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="The BackgroundColorTo extension method provides an easy way to have an animation to change the BackgroundColor of a VisualElement" />
                        <Label Text="Color:" />
                        <Picker Title="Color" />
                        <Label Text="Rate (ms):" />
                        <Entry Text="16" />
                        <Label Text="Duration (ms):" />
                        <Entry Text="1500" />
                        <Label Text="Easing function:" />
                        <Picker Title="Easing" />
                        <Button Text="Animate" Command="{Binding AnimateCommand}" BackgroundColor="DarkGreen" />
                        <Border BackgroundColor="White">
                            <Label Text="Watch My Background Color Change" />
                        </Border>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class ColorAnimationExtensionsViewModel {
                    public string SelectedColor { get; set; } = "DarkGreen";
                    public string BorderBackground { get; set; } = "#FFFFFF";
                    public string LabelColor { get; set; } = "#000000";
                    public string Status { get; set; } = "";
                    [RelayCommand]
                    async Task Animate() {
                        await Task.Delay(1);
                        throw new NotSupportedException("BackgroundColorTo / TextColorTo require UI element");
                    }
                }
                """),

            "KeyboardExtensions" => (
                "KeyboardExtensionsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.KeyboardExtensionsPage"
                             x:DataType="local:KeyboardExtensionsViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="The Keyboard extension method provides an easy way to open and close the SoftInput Keyboard device on platforms that support it." />
                        <Label Text="{Binding OperationResult}" />
                        <Entry Text="{Binding EntryText}" />
                        <Button Text="Show Keyboard" Command="{Binding ShowKeyboardCommand}" />
                        <Button Text="Hide Keyboard" Command="{Binding HideKeyboardCommand}" />
                        <Button Text="Check Keyboard State" Command="{Binding IsKeyboardShowingCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class KeyboardExtensionsViewModel {
                    public string OperationResult { get; set; } = "";
                    public string EntryText { get; set; } = "";
                    public bool SoftKeyboardOpen { get; set; }
                    [RelayCommand] void ShowKeyboard() { SoftKeyboardOpen = true; OperationResult = "Show Succeeded"; }
                    [RelayCommand] void HideKeyboard() { SoftKeyboardOpen = false; OperationResult = "Hide Succeeded"; }
                    [RelayCommand] void OnIsKeyboardShowing() {
                        OperationResult = SoftKeyboardOpen ? "Soft Input Is Currently Showing" : "Soft Input Is Currently Hidden";
                    }
                }
                """),

            "GravatarImageSource" => (
                "GravatarImageSourcePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.GravatarImageSourcePage"
                             x:DataType="local:GravatarImageSourceViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Image HeightRequest="128" WidthRequest="128">
                            <Image.Source>
                                <mct:GravatarImageSource Email="{Binding Email}" Image="{Binding DefaultGravatarSelected}" />
                            </Image.Source>
                        </Image>
                        <Button Text="Button">
                            <Button.ImageSource>
                                <mct:GravatarImageSource Email="{Binding Email}" Image="{Binding DefaultGravatarSelected}" />
                            </Button.ImageSource>
                        </Button>
                        <ImageButton HeightRequest="73" WidthRequest="72">
                            <ImageButton.Source>
                                <mct:GravatarImageSource Email="{Binding Email}" Image="{Binding DefaultGravatarSelected}" />
                            </ImageButton.Source>
                        </ImageButton>
                        <mct:AvatarView BorderWidth="2" CornerRadius="32,0,0,32" HeightRequest="128" WidthRequest="128">
                            <mct:AvatarView.Stroke>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Blue" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Stroke>
                            <mct:AvatarView.ImageSource>
                                <mct:GravatarImageSource Email="{Binding Email}" Image="{Binding DefaultGravatarSelected}" />
                            </mct:AvatarView.ImageSource>
                        </mct:AvatarView>
                        <Entry Text="{Binding Email}" />
                        <Picker ItemsSource="{Binding DefaultGravatarItems}" SelectedItem="{Binding DefaultGravatarSelected}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class GravatarImageSourceViewModel {
                    public string Email { get; set; } = "";
                    public string DefaultGravatarSelected { get; set; } = "MysteryPerson";
                    public string[] DefaultGravatarItems { get; set; } = new[] { "MysteryPerson", "Identicon" };
                }
                """),

            "AvatarViewBindableProperties" => (
                "AvatarViewBindablePropertiesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewBindablePropertiesPage"
                             x:DataType="local:AvatarViewBindablePropertiesViewModel">
                    <VerticalStackLayout Spacing="8">
                        <Label Text="AvatarView supports data binding." />
                        <mct:AvatarView Text="SW" TextColor="Blue" BackgroundColor="Yellow"
                                        ImageSource="https://aka.ms/campus.jpg" BorderWidth="4"
                                        WidthRequest="64" HeightRequest="64" CornerRadius="32"
                                        BorderColor="Red" FontSize="18" FontAttributes="Bold,Italic" />
                        <mct:AvatarView Text="ZS" TextColor="Yellow" BackgroundColor="Blue"
                                        ImageSource="avatar_icon.png" BorderWidth="2"
                                        WidthRequest="64" HeightRequest="64" CornerRadius="32"
                                        BorderColor="Yellow" FontSize="16" FontAttributes="Bold" />
                        <mct:AvatarView Text="SW" TextColor="Yellow" BackgroundColor="Green"
                                        BorderWidth="3" WidthRequest="48" HeightRequest="64"
                                        CornerRadius="16,16,0,0" BorderColor="Pink"
                                        FontSize="14" FontAttributes="Bold" />
                        <mct:AvatarView Text="SL" TextColor="White" BackgroundColor="Black"
                                        BorderWidth="0" WidthRequest="64" HeightRequest="48"
                                        CornerRadius="0,0,16,16" BorderColor="Red"
                                        FontSize="14" FontAttributes="Italic" />
                        <mct:AvatarView Text="Michelle Rodriguez" TextColor="Yellow" BackgroundColor="Gray"
                                        BorderWidth="1" WidthRequest="128" HeightRequest="72"
                                        CornerRadius="16,0,16,0" BorderColor="Orange"
                                        FontSize="14" FontAttributes="Italic" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewBindablePropertiesViewModel { }\n"),

            "AvatarViewBorders" => (
                "AvatarViewBordersPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewBordersPage"
                             x:DataType="local:AvatarViewBordersViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView supports all border properties." />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black"
                                        BorderWidth="0" WidthRequest="64" HeightRequest="64" CornerRadius="32" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black"
                                        BorderWidth="1" BorderColor="Red"
                                        WidthRequest="64" HeightRequest="64" CornerRadius="32" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black"
                                        BorderWidth="5" BorderColor="Green"
                                        WidthRequest="64" HeightRequest="64" CornerRadius="32" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black"
                                        BorderWidth="3" WidthRequest="64" HeightRequest="64" CornerRadius="32">
                            <mct:AvatarView.Stroke>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Blue" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Stroke>
                        </mct:AvatarView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewBordersViewModel { }\n"),

            "AvatarViewColors" => (
                "AvatarViewColorsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewColorsPage"
                             x:DataType="local:AvatarViewColorsViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView supports all colour properties for border, background and text." />
                        <mct:AvatarView Text="ZS" TextColor="Green" BackgroundColor="Red" BorderColor="Yellow"
                                        BorderWidth="1" WidthRequest="48" HeightRequest="48" CornerRadius="24" />
                        <mct:AvatarView Text="ZS" TextColor="Blue" BackgroundColor="Green" BorderColor="Red"
                                        BorderWidth="1" WidthRequest="48" HeightRequest="48" CornerRadius="24" />
                        <mct:AvatarView Text="ZS" TextColor="Yellow" BackgroundColor="Blue" BorderColor="Black"
                                        BorderWidth="1" WidthRequest="48" HeightRequest="48" CornerRadius="24" />
                        <mct:AvatarView Text="ZS" TextColor="Black" BorderColor="Yellow"
                                        BorderWidth="1" WidthRequest="48" HeightRequest="48" CornerRadius="24">
                            <mct:AvatarView.Background>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStopCollection>
                                        <GradientStop Offset="0.1" Color="Gold" />
                                        <GradientStop Offset="1.0" Color="Red" />
                                    </GradientStopCollection>
                                </LinearGradientBrush>
                            </mct:AvatarView.Background>
                        </mct:AvatarView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewColorsViewModel { }\n"),

            "AvatarViewDayOfWeek" => (
                "AvatarViewDayOfWeekPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewDayOfWeekPage"
                             x:DataType="local:AvatarViewDayOfWeekViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView sample as a Day of the Week." />
                        <mct:AvatarView Text="MON" TextColor="Black" BackgroundColor="#ABDEE6" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="TUE" TextColor="Black" BackgroundColor="#CBAACB" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="WED" TextColor="Black" BackgroundColor="#FFFF85" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="THU" TextColor="Black" BackgroundColor="#FFCC86" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="FRI" TextColor="Black" BackgroundColor="#F3B0C3" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="SAT" TextColor="Black" BackgroundColor="#CCE2CB" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                        <mct:AvatarView Text="SUN" TextColor="Black" BackgroundColor="#97C1A9" BorderColor="Black"
                                        BorderWidth="1" FontSize="14" WidthRequest="48" HeightRequest="48" CornerRadius="12" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewDayOfWeekViewModel { }\n"),

            "AvatarViewImages" => (
                "AvatarViewImagesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewImagesPage"
                             x:DataType="local:AvatarViewImagesViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView can use local or URL image sources." />
                        <Button Text="Set Image Source" Command="{Binding SetImageSourceButtonClickedCommand}" />
                        <mct:AvatarView Text="AV" ImageSource="avatar_icon.png" WidthRequest="32" HeightRequest="32" CornerRadius="16" />
                        <mct:AvatarView Text="ZS" ImageSource="avatar_icon.png" WidthRequest="32" HeightRequest="32" CornerRadius="16" />
                        <mct:AvatarView Text="ZS" ImageSource="https://aka.ms/campus.jpg" WidthRequest="48" HeightRequest="48" CornerRadius="24" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class AvatarViewImagesViewModel {
                    public string Status { get; set; } = "";
                    public string DelayedSource { get; set; } = "";
                    [RelayCommand] void SetImageSourceButtonClicked() { DelayedSource = "avatar_icon.png"; }
                }
                """),

            "AvatarViewKeyboard" => (
                "AvatarViewKeyboardPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewKeyboardPage"
                             x:DataType="local:AvatarViewKeyboardViewModel">
                    <VerticalStackLayout Spacing="12">
                        <VerticalStackLayout.Resources>
                            <ResourceDictionary>
                                <Style x:Key="AvatarViewSamplesBase" TargetType="mct:AvatarView">
                                    <Setter Property="BackgroundColor" Value="Black" />
                                    <Setter Property="Text" Value="ZS" />
                                    <Setter Property="TextColor" Value="White" />
                                    <Setter Property="BorderColor" Value="White" />
                                </Style>
                                <Style x:Key="KeyboardKey" BasedOn="{StaticResource AvatarViewSamplesBase}" TargetType="mct:AvatarView">
                                    <Setter Property="CornerRadius" Value="24,24,24,24" />
                                    <Setter Property="WidthRequest" Value="48" />
                                    <Setter Property="HeightRequest" Value="32" />
                                    <Setter Property="BorderColor" Value="White" />
                                    <Setter Property="TextColor" Value="White" />
                                </Style>
                                <Style x:Key="KeyboardKeyNumber" BasedOn="{StaticResource KeyboardKey}" TargetType="mct:AvatarView">
                                    <Setter Property="BackgroundColor" Value="#80AA0000" />
                                </Style>
                                <Style x:Key="KeyboardKeyChar" BasedOn="{StaticResource KeyboardKey}" TargetType="mct:AvatarView">
                                    <Setter Property="BackgroundColor" Value="#30AA0000" />
                                </Style>
                                <Style x:Key="SampleKeyboard" TargetType="Grid">
                                    <Setter Property="Padding" Value="4" />
                                    <Setter Property="BackgroundColor" Value="Red" />
                                    <Setter Property="ColumnSpacing" Value="4" />
                                    <Setter Property="RowSpacing" Value="4" />
                                </Style>
                            </ResourceDictionary>
                        </VerticalStackLayout.Resources>
                        <Label Text="AvatarView sample as a Keyboard." />
                        <Grid Style="{StaticResource SampleKeyboard}"
                              RowDefinitions="40,40,40,40" ColumnDefinitions="56,56,56">
                            <mct:AvatarView Grid.Row="0" Grid.Column="0" Text="1" Style="{StaticResource KeyboardKeyNumber}" WidthRequest="48" HeightRequest="32" />
                            <mct:AvatarView Grid.Row="0" Grid.Column="1" Text="2" Style="{StaticResource KeyboardKeyNumber}" WidthRequest="48" HeightRequest="32" />
                            <mct:AvatarView Grid.Row="0" Grid.Column="2" Text="3" Style="{StaticResource KeyboardKeyNumber}" WidthRequest="48" HeightRequest="32" />
                            <mct:AvatarView Grid.Row="3" Grid.Column="0" Text="," Style="{StaticResource KeyboardKeyChar}" WidthRequest="48" HeightRequest="32" />
                            <mct:AvatarView Grid.Row="3" Grid.Column="1" Text="0" Style="{StaticResource KeyboardKeyNumber}" WidthRequest="48" HeightRequest="32" />
                            <mct:AvatarView Grid.Row="3" Grid.Column="2" Text="." Style="{StaticResource KeyboardKeyChar}" WidthRequest="48" HeightRequest="32" />
                        </Grid>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewKeyboardViewModel { }\n"),

            "AvatarViewRating" => (
                "AvatarViewRatingPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewRatingPage"
                             x:DataType="local:AvatarViewRatingViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView sample as a Ratings." />
                        <mct:AvatarView Text="1" TextColor="Black" BorderColor="Silver" WidthRequest="48" HeightRequest="48"
                                        StrokeShape="Polyline 24,0 29,16 48,18 34,30 38,48 24,37 10,48 14,30 0,18 19,16">
                            <mct:AvatarView.Background>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Gold" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Background>
                        </mct:AvatarView>
                        <mct:AvatarView Text="5" TextColor="Black" BorderColor="Silver" WidthRequest="48" HeightRequest="48"
                                        StrokeShape="Polyline 24,0 29,16 48,18 34,30 38,48 24,37 10,48 14,30 0,18 19,16">
                            <mct:AvatarView.Background>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Gold" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Background>
                            <mct:AvatarView.Clip>
                                <RectangleGeometry Rect="0,0,24,48" />
                            </mct:AvatarView.Clip>
                        </mct:AvatarView>
                        <mct:AvatarView Text="1" ImageSource="avatar_icon.png" WidthRequest="48" HeightRequest="48"
                                        StrokeShape="Polyline 24,0 29,16 48,18 34,30 38,48 24,37 10,48 14,30 0,18 19,16">
                            <mct:AvatarView.Background>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Gold" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Background>
                        </mct:AvatarView>
                        <mct:AvatarView Text="2" ImageSource="https://aka.ms/campus.jpg" WidthRequest="48" HeightRequest="48"
                                        StrokeShape="Polyline 24,0 29,16 48,18 34,30 38,48 24,37 10,48 14,30 0,18 19,16">
                            <mct:AvatarView.Background>
                                <LinearGradientBrush EndPoint="0,1">
                                    <GradientStop Offset="0.1" Color="Gold" />
                                    <GradientStop Offset="1.0" Color="Red" />
                                </LinearGradientBrush>
                            </mct:AvatarView.Background>
                        </mct:AvatarView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewRatingViewModel { }\n"),

            "AvatarViewShadows" => (
                "AvatarViewShadowsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewShadowsPage"
                             x:DataType="local:AvatarViewShadowsViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView supports the Shadow property." />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="32" BorderWidth="1">
                            <mct:AvatarView.Shadow>
                                <Shadow Brush="Red" Opacity="0.5" Radius="10" Offset="10,10" />
                            </mct:AvatarView.Shadow>
                        </mct:AvatarView>
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="16" BorderWidth="1">
                            <mct:AvatarView.Shadow>
                                <Shadow Brush="Green" Opacity="0.5" Radius="10" Offset="10,10" />
                            </mct:AvatarView.Shadow>
                        </mct:AvatarView>
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="32,32,32,0" BorderWidth="1"
                                        Rotation="45">
                            <mct:AvatarView.Shadow>
                                <Shadow Brush="Teal" Opacity="0.5" Radius="10" Offset="10,10" />
                            </mct:AvatarView.Shadow>
                        </mct:AvatarView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewShadowsViewModel { }\n"),

            "AvatarViewShapes" => (
                "AvatarViewShapesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewShapesPage"
                             x:DataType="local:AvatarViewShapesViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView supports the .NET MAUI CornerRadius property to modify its shape." />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="24" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="12" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="24,24,0,0" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="48" HeightRequest="48" CornerRadius="24,24,24,0" BorderWidth="1"
                                        Rotation="45" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewShapesViewModel { }\n"),

            "AvatarViewSizes" => (
                "AvatarViewSizesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AvatarViewSizesPage"
                             x:DataType="local:AvatarViewSizesViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="AvatarView can be set to any size and supports font properties." />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="16" HeightRequest="16" CornerRadius="8" FontSize="6" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="32" HeightRequest="32" CornerRadius="16" FontSize="8"
                                        FontAttributes="Italic" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="64" HeightRequest="64" CornerRadius="32" BorderWidth="1" />
                        <mct:AvatarView Text="ZS" TextColor="White" BackgroundColor="Black" BorderColor="White"
                                        WidthRequest="128" HeightRequest="128" CornerRadius="64" FontSize="24"
                                        FontAttributes="Bold" BorderWidth="1" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarViewSizesViewModel { }\n"),

            "StylePopup" => (
                "StylePopupPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StylePopupPage"
                             x:DataType="local:StylePopupViewModel">
                    <VerticalStackLayout Spacing="8">
                        <Label Text="This sample demonstrates various ways of using applying a Style to a Popup" />
                        <Button Text="Implicit Style" Command="{Binding DisplayImplicitStylePopupCommand}" />
                        <Button Text="Explicit Style" Command="{Binding DisplayExplicitStylePopupCommand}" />
                        <Button Text="Dynamic Style" Command="{Binding DisplayDynamicStylePopupCommand}" />
                        <Button Text="Close" Command="{Binding ClosePopupCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class StylePopupViewModel {
                    public bool IsPopupOpen { get; set; }
                    public string PopupTitle { get; set; } = "";
                    public string PopupBody { get; set; } = "";
                    public string PopupAccent { get; set; } = "#1976D2";
                    public string Status { get; set; } = "";
                    [RelayCommand] void DisplayImplicitStylePopup() { }
                    [RelayCommand] void DisplayExplicitStylePopup() { }
                    [RelayCommand] void DisplayDynamicStylePopup() { }
                    [RelayCommand] void ClosePopup() { }
                }
                """),

            "PopupSizingIssues" => (
                "PopupSizingIssuesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.PopupSizingIssuesPage"
                             x:DataType="local:PopupSizingIssuesViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="Select a container to show a popup" />
                        <Label Text="{Binding SelectedContainer}" />
                        <Button Text="Select Container" Command="{Binding SelectContainerCommand}" CommandParameter="VerticalStackLayout" />
                        <Button Text="Show Popup" Command="{Binding ShowPopupCommand}" />
                        <Button Text="Close" Command="{Binding ClosePopupCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class PopupSizingIssuesViewModel {
                    public string SelectedContainer { get; set; } = "VerticalStackLayout";
                    public bool IsPopupOpen { get; set; }
                    public string Status { get; set; } = "";
                    [RelayCommand] void ShowPopup() { }
                    [RelayCommand] void SelectContainer(string value) { SelectedContainer = value; }
                    [RelayCommand] void ClosePopup() { }
                }
                """),

            "ShowPopupInOnAppearing" => (
                "ShowPopupInOnAppearingPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ShowPopupInOnAppearingPage"
                             x:DataType="local:ShowPopupInOnAppearingViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="Appearing popup sample" />
                        <Label Text="{Binding Status}" />
                        <Button Text="Show Appearing Popup" Command="{Binding ShowAppearingPopupCommand}" />
                        <Button Text="Close" Command="{Binding ClosePopupCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class ShowPopupInOnAppearingViewModel {
                    public bool HasPopupBeenShown { get; set; }
                    public bool IsPopupOpen { get; set; }
                    public string Status { get; set; } = "";
                    [RelayCommand] void ShowAppearingPopup() { }
                    [RelayCommand] void ClosePopup() { }
                }
                """),

            "Popups" => (
                "PopupsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.PopupsPage"
                             x:DataType="local:PopupsViewModel">
                    <ScrollView>
                        <VerticalStackLayout Spacing="12">
                            <Button Text="Simple Popup" Command="{Binding HandleSimplePopupButtonClickedCommand}" />
                            <Button Text="Opened Event Simple Popup" Command="{Binding HandleOpenedEventSimplePopupButtonClickedCommand}" />
                            <Button Text="Handle Return Result Popup" Command="{Binding HandleReturnResultPopupButtonClickedCommand}" />
                            <Button Text="Custom Positioning Popup" Command="{Binding HandlePopupPositionButtonClickedCommand}" />
                            <Button Text="Close" Command="{Binding ClosePopupCommand}" />
                            <Button Text="Close Outside" Command="{Binding ClosePopupOutsideCommand}" />
                            <Button Text="Close Return Result" Command="{Binding CloseReturnResultCommand}" />
                            <Button Text="Close Alert" Command="{Binding CloseAlertCommand}" />
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class PopupsViewModel {
                    public bool IsPopupOpen { get; set; }
                    public bool AllowOutsideDismiss { get; set; } = true;
                    public bool IsAlertOpen { get; set; }
                    public string PopupKind { get; set; } = "";
                    public string PopupTitle { get; set; } = "";
                    public string PopupBody { get; set; } = "";
                    public string AlertTitle { get; set; } = "";
                    public string AlertBody { get; set; } = "";
                    public string PageOverlayBackgroundColor { get; set; } = "#33000000";
                    public string NavigateTo { get; set; } = "";
                    public string Status { get; set; } = "";
                    [RelayCommand] void HandleSimplePopupButtonClicked() { }
                    [RelayCommand] void HandleOpenedEventSimplePopupButtonClicked() { }
                    [RelayCommand] void HandleReturnResultPopupButtonClicked() { }
                    [RelayCommand] void HandlePopupPositionButtonClicked() { NavigateTo = "PopupPosition"; }
                    [RelayCommand] void OpenedEventTick() { }
                    [RelayCommand] void SampleMsg() { }
                    [RelayCommand] void ClosePopup() { }
                    [RelayCommand] void ClosePopupOutside() { }
                    [RelayCommand] void CloseReturnResult() { }
                    [RelayCommand] void CloseAlert() { }
                }
                """),

            "PopupPosition" => (
                "PopupPositionPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.PopupPositionPage"
                             x:DataType="local:PopupPositionViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="Popups can be positioned anywhere on the screen using VerticalOptions and HorizontalOptions. Tap the arrows below to see how this works." />
                        <Button Text="Center" Command="{Binding DisplayPopupCommand}" CommandParameter="Center" />
                        <Button Text="Close" Command="{Binding ClosePopupCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class PopupPositionViewModel {
                    public bool IsPopupOpen { get; set; }
                    public string LastPopupPosition { get; set; } = "Center";
                    public string Status { get; set; } = "";
                    [RelayCommand] void DisplayPopup(string position) { LastPopupPosition = position; IsPopupOpen = true; }
                    [RelayCommand] void ClosePopup() { IsPopupOpen = false; }
                }
                """),

            "AppTheme" => (
                "AppThemePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.AppThemePage"
                             x:DataType="local:AppThemeViewModel">
                    <ContentPage.Resources>
                        <mct:AppThemeColor Light="Green" Dark="Red" x:Key="LabelTextColor" />
                        <mct:AppThemeObject Light="dotnet_bot.png" Dark="avatar_icon.png" x:Key="ImageSource" />
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="14">
                        <Label Text="This color comes from the resource dictionary!"
                               TextColor="{mct:AppThemeResource LabelTextColor}" />
                        <Image WidthRequest="100" HeightRequest="100"
                               Source="{mct:AppThemeResource ImageSource}" />
                        <HorizontalStackLayout>
                            <Switch Toggled="Switch_Toggled" />
                            <Label Text="Toggle Dark/Light Theme" />
                        </HorizontalStackLayout>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class AppThemeViewModel {
                }
                """),

            "NavigationBar" => (
                "NavigationBarPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.NavigationBarPage"
                             x:DataType="local:NavigationBarViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="Slide to change NavigationBar color" />
                        <Slider Value="{Binding RedSliderValue}" Minimum="0" Maximum="255" />
                        <Slider Value="{Binding GreenSliderValue}" Minimum="0" Maximum="255" />
                        <Slider Value="{Binding BlueSliderValue}" Minimum="0" Maximum="255" />
                        <Label Text="{Binding NavigationBarStyle}" />
                        <Button Text="Set Red" Command="{Binding SetRedCommand}" />
                        <Button Text="Set Green" Command="{Binding SetGreenCommand}" />
                        <Button Text="Set Blue" Command="{Binding SetBlueCommand}" />
                        <Button Text="Set Style" Command="{Binding SetStyleCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class NavigationBarViewModel {
                    public int RedSliderValue { get; set; }
                    public int GreenSliderValue { get; set; }
                    public int BlueSliderValue { get; set; }
                    public string NavigationBarStyle { get; set; } = "Default";
                    public string Status { get; set; } = "";
                    [RelayCommand] void SetRed() { }
                    [RelayCommand] void SetGreen() { }
                    [RelayCommand] void SetBlue() { }
                    [RelayCommand] void SetStyle() { }
                }
                """),

            "MediaElement" => (
                "MediaElementPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MediaElementPage"
                             x:DataType="local:MediaElementViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="{Binding Status}" />
                        <Button Text="Play" Command="{Binding PlayClickedCommand}" />
                        <Button Text="Pause" Command="{Binding PauseClickedCommand}" />
                        <Button Text="Stop" Command="{Binding StopClickedCommand}" />
                        <Button Text="Mute" Command="{Binding MuteClickedCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class MediaElementViewModel {
                    public bool IsPlaying { get; set; }
                    public bool ShouldMute { get; set; }
                    public string Position { get; set; } = "0:00";
                    public string Status { get; set; } = "Ready";
                    [RelayCommand] void PlayClicked() { }
                    [RelayCommand] void PauseClicked() { }
                    [RelayCommand] void StopClicked() { }
                    [RelayCommand] void MuteClicked() { }
                }
                """),

            "DrawingView" => (
                "DrawingViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DrawingViewPage"
                             x:DataType="local:DrawingViewViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="{Binding Status}" />
                        <Button Text="Add new line" Command="{Binding AddNewLineCommand}" />
                        <Button Text="Clear all lines" Command="{Binding ClearLinesCommand}" />
                        <Button Text="Load points" Command="{Binding LoadPointsButtonClickedCommand}" />
                        <mct:DrawingView LineColor="Green" LineWidth="5" WidthRequest="300" HeightRequest="200" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                using System.Collections.Generic;
                public partial class DrawingViewViewModel {
                    public List<string> Lines { get; set; } = new();
                    public double CanvasWidth { get; set; } = 300;
                    public double CanvasHeight { get; set; } = 200;
                    public int LineCount { get; set; }
                    public string Logs { get; set; } = "";
                    public string Status { get; set; } = "";
                    [RelayCommand] void AddNewLine() { }
                    [RelayCommand] void ClearLines() { }
                    [RelayCommand] void LoadPointsButtonClicked() { }
                }
                """),

            "CameraView" => (
                "CameraViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CameraViewPage"
                             x:DataType="local:CameraViewViewModel">
                    <VerticalStackLayout Spacing="12">
                        <mct:CameraView HeightRequest="280" />
                        <Button Text="Start" Command="{Binding StartCameraPreviewCommand}" />
                        <Button Text="Stop" Command="{Binding StopCameraPreviewCommand}" />
                        <Button Text="Capture" Command="{Binding CaptureImageCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class CameraViewViewModel {
                    public bool IsPreviewing { get; set; }
                    public int CaptureSeq { get; set; }
                    public string Status { get; set; } = "";
                    [RelayCommand] void StartCameraPreview() { IsPreviewing = true; }
                    [RelayCommand] void StopCameraPreview() { IsPreviewing = false; }
                    [RelayCommand] void CaptureImage() { CaptureSeq++; }
                }
                """),

            "ImageView" => (
                "ImageViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.ImageViewPage"
                             x:DataType="local:ImageViewViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Image Source="{Binding SelectedImage}" />
                        <Button Text="dotnet_bot" Command="{Binding SelectImageCommand}" CommandParameter="dotnet_bot.png" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class ImageViewViewModel {
                    public string SelectedImage { get; set; } = "dotnet_bot.png";
                    public string Status { get; set; } = "dotnet_bot.png";
                    [RelayCommand] void SelectImage(string value) { SelectedImage = value; }
                }
                """),

            "SemanticOrderView" => (
                "SemanticOrderViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SemanticOrderViewPage"
                             x:DataType="local:SemanticOrderViewViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="{Binding Status}" />
                        <Button Text="Reorder" Command="{Binding ReorderCommand}" />
                        <Button Text="Reset" Command="{Binding ResetOrderCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                using System.Collections.Generic;
                public partial class SemanticOrderViewViewModel {
                    public List<string> Order { get; set; } = new() { "Title", "Description", "Action" };
                    public string Status { get; set; } = "Default order";
                    [RelayCommand] void Reorder() { }
                    [RelayCommand] void ResetOrder() { }
                }
                """),

            "RatingViewXaml" => (
                "RatingViewXamlPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.RatingViewXamlPage"
                             x:DataType="local:RatingViewXamlViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="{Binding Status}" />
                        <Button Text="+" Command="{Binding IncRatingCommand}" />
                        <Button Text="-" Command="{Binding DecRatingCommand}" />
                        <Button Text="Max+" Command="{Binding IncMaxCommand}" />
                        <Button Text="Max-" Command="{Binding DecMaxCommand}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class RatingViewXamlViewModel {
                    public int Rating { get; set; } = 3;
                    public int MaximumRatings { get; set; } = 5;
                    public string Shape { get; set; } = "Star";
                    public string Status { get; set; } = "Rating 3 / 5";
                    [RelayCommand] void IncRating() { }
                    [RelayCommand] void DecRating() { }
                    [RelayCommand] void IncMax() { }
                    [RelayCommand] void DecMax() { }
                }
                """),

            "ChangeStateWithAnimation" => (
                "StateContainerPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.StateContainerPage"
                             x:DataType="local:StateContainerViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Button Text="Change State with default fade animation"
                                Command="{Binding ChangeStateWithFadeAnimationCommand}"
                                IsEnabled="{Binding CanAnimationStateChange}" />
                        <Button Text="Change State with custom animation"
                                Command="{Binding ChangeStateWithCustomAnimationCommand}"
                                IsEnabled="{Binding CanAnimationStateChange}" />
                        <Grid>
                            <Button BackgroundColor="Red" />
                            <Button BackgroundColor="Green" />
                            <Button BackgroundColor="Blue" />
                        </Grid>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using CommunityToolkit.Mvvm.Input;
                public partial class StateContainerViewModel {
                    public bool CanAnimationStateChange { get; set; } = true;
                    public string AnimationGridState { get; set; } = "";
                    public string Status { get; set; } = "";
                    [RelayCommand]
                    void ChangeStateWithFadeAnimation() {
                        throw new NotSupportedException("StateContainer.ChangeStateWithAnimation");
                    }
                    [RelayCommand]
                    void ChangeStateWithCustomAnimation() {
                        throw new NotSupportedException("StateContainer.ChangeStateWithAnimation");
                    }
                    [RelayCommand] void AnimationGridAfterOut() { }
                    [RelayCommand] void AnimationGridAfterIn() { }
                }
                """),

            "EasingCard" => (
                "EasingsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             xmlns:local="clr-namespace:Test"
                             xmlns:ext="clr-namespace:Test"
                             x:Class="Test.EasingsPage"
                             x:DataType="local:EasingsViewModel">
                    <VerticalStackLayout Spacing="12">
                        <Label Text="{x:Static ext:MaterialIcons.TouchApp}" />
                        <FlexLayout Wrap="Wrap" JustifyContent="Center">
                            <controls:EasingCard CardTitle="BounceIn"
                                                 EasingStyle="{x:Static Easing.BounceIn}">
                                <Path Data="M1 84c39 1 82.75 1 123-83"
                                      Stroke="Pink" />
                            </controls:EasingCard>
                            <Label Text="Custom easings"
                                   FlexLayout.Basis="100%" />
                            <controls:EasingCard CardTitle="QuadIn"
                                                 EasingStyle="{x:Static Easing.CubicIn}">
                                <Path Data="M1 84c12.75 1 61.5 1 123-83"
                                      Stroke="Pink" />
                            </controls:EasingCard>
                        </FlexLayout>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class EasingsViewModel { }
                public static class MaterialIcons { public const string TouchApp = "\ue913"; }
                """),

            "FlexLayoutColumnCard" => (
                "FlexLayoutDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.FlexLayoutDemoPage"
                             Title="FlexLayout">
                    <ScrollView Orientation="Both">
                        <FlexLayout>
                            <Border WidthRequest="300" HeightRequest="530">
                                <FlexLayout Direction="Column">
                                    <Label Text="Seated Monkey" />
                                    <Label Text="This monkey is laid back." />
                                    <Image Source="seatedmonkey.jpg"
                                           WidthRequest="180"
                                           HeightRequest="180"
                                           FlexLayout.Order="-1"
                                           FlexLayout.AlignSelf="Center" />
                                    <Label FlexLayout.Grow="1" />
                                    <Button Text="Learn more" />
                                </FlexLayout>
                            </Border>
                        </FlexLayout>
                    </ScrollView>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class FlexLayoutDemoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ControlTemplateHome" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:models="clr-namespace:Test.Models"
                             x:Class="Test.MainPage"
                             x:DataType="local:MainPage"
                             Title="Control templates"
                             NavigationPage.HasNavigationBar="False">
                    <ContentPage.Resources>
                        <DataTemplate x:Key="DemoCardTemplate" x:DataType="models:DemoInfo">
                            <Border Padding="14">
                                <Label Text="{Binding Title}" />
                            </Border>
                        </DataTemplate>
                    </ContentPage.Resources>
                    <ScrollView>
                        <VerticalStackLayout Padding="20" Spacing="10">
                            <Grid>
                                <Ellipse Fill="#1AFFFFFF"
                                         WidthRequest="240"
                                         HeightRequest="240"
                                         HorizontalOptions="End"
                                         VerticalOptions="Start"
                                         Margin="0,-110,-80,0" />
                                <Ellipse Fill="#12FFFFFF"
                                         WidthRequest="160"
                                         HeightRequest="160"
                                         HorizontalOptions="Start"
                                         VerticalOptions="End"
                                         Margin="-60,0,0,-90" />
                                <Label Text="Control templates" />
                            </Grid>
                            <VerticalStackLayout BindableLayout.ItemsSource="{Binding ControlDemos}"
                                                 BindableLayout.ItemTemplate="{StaticResource DemoCardTemplate}"
                                                 Spacing="10" />
                            <VerticalStackLayout BindableLayout.ItemsSource="{Binding PageDemos}"
                                                 BindableLayout.ItemTemplate="{StaticResource DemoCardTemplate}"
                                                 Spacing="10" />
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Windows.Input;
                using Test.Models;
                public partial class MainPage
                {
                    public MainPage() { BindingContext = this; }
                    static readonly object ControlAccent = new();
                    static readonly object PageAccent = new();
                    public IReadOnlyList<DemoInfo> ControlDemos { get; } =
                    [
                        new("TemplateBinding", "Template parameters with TemplateBinding", "Link", typeof(DetailPage), ControlAccent),
                        new("RelativeSource binding", "Bind to the TemplatedParent", "AccountTree", typeof(DetailPage), ControlAccent),
                    ];
                    public IReadOnlyList<DemoInfo> PageDemos { get; } =
                    [
                        new("ContentPresenter", "Show page content inside a template", "WebAsset", typeof(DetailPage), PageAccent),
                        new("Change template at runtime", "GetTemplateChild in OnApplyTemplate", "FindInPage", typeof(DetailPage), PageAccent),
                    ];
                    public ICommand NavigateCommand { get; } = new Command<Type>(async _ => { await Navigation.PushAsync(new DetailPage()); });
                }
                public class DetailPage : ContentPage { }
                namespace Test.Models;
                public record DemoInfo(string Title, string Description, string Glyph, Type Page, object Accent);
                """),

            "ControlTemplateCard" => (
                "CardPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.CardPage"
                             Title="TemplateBinding">
                    <ContentPage.Resources>
                        <ControlTemplate x:Key="CardViewControlTemplate">
                            <Border Padding="16" StrokeThickness="1">
                                <Border.Shadow>
                                    <Shadow Brush="Black" Offset="0,6" Radius="16" Opacity="0.12" />
                                </Border.Shadow>
                                <VerticalStackLayout Spacing="8">
                                    <Image Source="{TemplateBinding IconImageSource}" WidthRequest="40" HeightRequest="40" />
                                    <Label Text="{TemplateBinding CardTitle}" FontSize="20" />
                                    <Label Text="{TemplateBinding CardDescription}" />
                                </VerticalStackLayout>
                            </Border>
                        </ControlTemplate>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="20">
                        <controls:CardView CardTitle="John Doe"
                                           CardDescription="Lorem ipsum"
                                           IconImageSource="man.png"
                                           ControlTemplate="{StaticResource CardViewControlTemplate}" />
                        <controls:CardView CardTitle="Jane Doe"
                                           CardDescription="Phasellus"
                                           IconImageSource="woman.png"
                                           ControlTemplate="{StaticResource CardViewControlTemplate}" />
                        <controls:CardView CardTitle=".NET Bot"
                                           CardDescription="Aliquam"
                                           IconImageSource="dotnet_bot.png"
                                           ControlTemplate="{StaticResource CardViewControlTemplate}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class CardPage { }
                public partial class OtherCardPage { }
                public partial class PeoplePage { }
                public class PeopleViewModel
                {
                    public System.Collections.ObjectModel.ObservableCollection<Person> People { get; } = new()
                    {
                        new Person { Name = "John Doe", Description = "Lorem ipsum" }
                    };
                    public System.Windows.Input.ICommand DeletePersonCommand { get; }
                    public PeopleViewModel()
                    {
                        DeletePersonCommand = new Microsoft.Maui.Controls.Command((name) =>
                        {
                            People.Remove(People.FirstOrDefault(p => p.Name.Equals(name)));
                        });
                    }
                }
                public class Person
                {
                    public string Name { get; set; }
                    public string Description { get; set; }
                }
                """),

            "ControlTemplateChrome" => (
                "ChromePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <controls:HeaderFooterPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.ChromePage"
                             Title="ContentPresenter"
                             HeaderText="MyApp"
                             ControlTemplate="{StaticResource SecondaryColorTemplate}">
                    <ContentPage.Resources>
                        <ControlTemplate x:Key="SecondaryColorTemplate">
                            <Grid RowDefinitions="0.1*,0.8*,0.1*">
                                <Label Text="{TemplateBinding HeaderText}" />
                                <ContentPresenter Grid.Row="1" />
                                <Grid Grid.Row="2">
                                    <Label x:Name="changeThemeLabel" Text="Change Theme">
                                        <Label.GestureRecognizers>
                                            <TapGestureRecognizer Tapped="OnChangeThemeLabelTapped" />
                                        </Label.GestureRecognizers>
                                    </Label>
                                    <controls:HyperlinkLabel Text="Help"
                                                             TextDecorations="Underline"
                                                             Url="https://learn.microsoft.com/dotnet/maui/" />
                                </Grid>
                            </Grid>
                        </ControlTemplate>
                    </ContentPage.Resources>
                    <Label Text="Inside the template" />
                </controls:HeaderFooterPage>
                """,
                "namespace Test;\npublic partial class ChromePage { }\n"),

            "DataTemplateHome" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:models="clr-namespace:Test.Models"
                             x:Class="Test.MainPage"
                             x:DataType="local:MainPage"
                             Title="Data templates"
                             NavigationPage.HasNavigationBar="False">
                    <ScrollView>
                        <VerticalStackLayout>
                            <Label Text="Data templates" />
                            <VerticalStackLayout BindableLayout.ItemsSource="{Binding Demos}">
                                <BindableLayout.ItemTemplate>
                                    <DataTemplate x:DataType="models:DemoInfo">
                                        <Border Style="{StaticResource Card}">
                                            <Grid ColumnDefinitions="Auto,*,Auto">
                                                <Border WidthRequest="44" HeightRequest="44" Background="{StaticResource Violet}">
                                                    <Label Text="{Binding Glyph}" FontFamily="MaterialIcons" />
                                                </Border>
                                                <VerticalStackLayout Grid.Column="1">
                                                    <Label Text="{Binding Title}" Style="{StaticResource Headline}" />
                                                    <Label Text="{Binding Description}" Style="{StaticResource Caption}" />
                                                </VerticalStackLayout>
                                                <Label Grid.Column="2"
                                                       Text="›"
                                                       TextColor="{AppThemeBinding Light={StaticResource TextTertiaryLight}, Dark={StaticResource TextTertiaryDark}}" />
                                            </Grid>
                                        </Border>
                                    </DataTemplate>
                                </BindableLayout.ItemTemplate>
                            </VerticalStackLayout>
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Windows.Input;
                using Test.Models;
                public partial class MainPage
                {
                    public ICommand NavigateCommand { get; private set; }
                    public IReadOnlyList<DemoInfo> Demos { get; } =
                    [
                        new("No data template", "CollectionView displays each item's ToString()", MaterialIcons.Notes, typeof(WithoutDataTemplatePage)),
                        new("Inline template", "A DataTemplate set as the ItemTemplate", MaterialIcons.ViewList, typeof(WithDataTemplatePage)),
                        new("Template from a type", "A DataTemplate that creates a ContentView", MaterialIcons.Widgets, typeof(WithDataTemplatePageFromType)),
                        new("Template selector", "A DataTemplateSelector picks a template per item", MaterialIcons.AltRoute, typeof(WithDataTemplateSelectorPage)),
                    ];
                    public MainPage()
                    {
                        NavigateCommand = new Command<Type>(async (Type pageType) =>
                        {
                            await Navigation.PushAsync((Page)Activator.CreateInstance(pageType)!);
                        });
                        BindingContext = this;
                    }
                }
                public class WithoutDataTemplatePage : ContentPage { }
                public class WithDataTemplatePage : ContentPage { }
                public class WithDataTemplatePageFromType : ContentPage { }
                public class WithDataTemplateSelectorPage : ContentPage { }
                """),

            "DataTemplateLists" => (
                "WithDataTemplatePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.WithDataTemplatePage"
                             Title="Inline template">
                    <CollectionView>
                        <CollectionView.ItemsSource>
                            <x:Array Type="{x:Type local:Person}">
                                <local:Person Name="Steve" Age="21" Location="USA" />
                                <local:Person Name="John" Age="37" Location="USA" />
                            </x:Array>
                        </CollectionView.ItemsSource>
                        <CollectionView.ItemTemplate>
                            <DataTemplate x:DataType="local:Person">
                                <Grid ColumnDefinitions="Auto,0.5*,0.2*,0.3*">
                                    <Label Text="{x:Static local:MaterialIcons.Person}" FontFamily="MaterialIcons" />
                                    <Label Grid.Column="1" Text="{Binding Name}" FontAttributes="Bold" />
                                    <Label Grid.Column="2" Text="{Binding Age}" />
                                    <Label Grid.Column="3" Text="{Binding Location}" />
                                </Grid>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class WithDataTemplatePage : Microsoft.Maui.Controls.ContentPage { public WithDataTemplatePage() { } }\npublic class Person { public string Name { get; set; } public int Age { get; set; } public string Location { get; set; } public DateTime DateOfBirth { get; set; } }\npublic static class MaterialIcons { public const string Person = \"\\ue7fd\"; public const string Check = \"\\ue5ca\"; public const string Close = \"\\ue5cd\"; }\n"),

            "DataBindingHome" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:models="clr-namespace:Test.Models"
                             x:Class="Test.MainPage"
                             x:DataType="local:MainPage"
                             Title="Data binding"
                             NavigationPage.HasNavigationBar="False">
                    <Grid RowDefinitions="Auto,Auto,*">
                        <Label Text="{Binding DemoCount, StringFormat='{0} demos of bindings, converters, commands, and more.'}" />
                        <VerticalStackLayout Grid.Row="1">
                            <SearchBar Placeholder="Search demos" TextChanged="OnSearchTextChanged" />
                            <CollectionView ItemsSource="{Binding FilterOptions}"
                                            HeightRequest="44"
                                            Margin="-20,0">
                                <CollectionView.ItemsLayout>
                                    <LinearItemsLayout Orientation="Horizontal" ItemSpacing="8" />
                                </CollectionView.ItemsLayout>
                                <CollectionView.ItemTemplate>
                                    <DataTemplate x:DataType="models:DemoCategory">
                                        <Label Text="{Binding Name}" />
                                    </DataTemplate>
                                </CollectionView.ItemTemplate>
                            </CollectionView>
                        </VerticalStackLayout>
                        <CollectionView Grid.Row="2"
                                        ItemsSource="{Binding Groups}"
                                        IsGrouped="True">
                            <CollectionView.ItemTemplate>
                                <DataTemplate x:DataType="models:DemoInfo">
                                    <Label Text="{Binding Title}" />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                            <CollectionView.EmptyView>
                                <Label Text="No demos found" />
                            </CollectionView.EmptyView>
                        </CollectionView>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Windows.Input;
                using Test.Models;
                public partial class MainPage
                {
                    public MainPage() { BindingContext = this; }
                    public IReadOnlyList<DemoGroup> Groups { get; private set; } = [];
                    public IReadOnlyList<DemoCategory> FilterOptions { get; } = [];
                    public int DemoCount => DemoCatalog.Demos.Count;
                    public ICommand NavigateCommand { get; } = new Command<DemoInfo>(async demo =>
                    {
                        await Navigation.PushAsync((Page)Activator.CreateInstance(demo.PageType)!);
                    });
                    void OnSearchTextChanged(object sender, TextChangedEventArgs e) { }
                }
                public class DetailPage : ContentPage { }
                """),

            "HslColorSelector" => (
                "CompiledColorSelectorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CompiledColorSelectorPage"
                             x:DataType="local:HslColorViewModel"
                             Title="Compiled color selector">
                    <ContentPage.BindingContext>
                        <local:HslColorViewModel Color="Sienna" />
                    </ContentPage.BindingContext>
                    <VerticalStackLayout>
                        <BoxView Color="{Binding Color}" HeightRequest="160" CornerRadius="16" />
                        <Label Text="{Binding Name}" />
                        <Slider Value="{Binding Hue}" />
                        <Label Text="{Binding Hue, StringFormat='Hue = {0:F2}'}" />
                        <Slider Value="{Binding Saturation}" />
                        <Label Text="{Binding Saturation, StringFormat='Saturation = {0:F2}'}" />
                        <Slider Value="{Binding Luminosity}" />
                        <Label Text="{Binding Luminosity, StringFormat='Luminosity = {0:F2}'}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic class HslColorViewModel { public string Color { get; set; } public string Name { get; set; } public float Hue { get; set; } public float Saturation { get; set; } public float Luminosity { get; set; } }\n"),

            "NamedSliderRotation" => (
                "BasicXamlBindingPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BasicXamlBindingPage"
                             Title="XAML binding">
                    <VerticalStackLayout>
                        <Label Text="TEXT"
                               BindingContext="{x:Reference Name=slider}"
                               Rotation="{Binding Path=Value}" />
                        <Slider x:Name="slider" Maximum="360" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class BasicXamlBindingPage { }\n"),

            "ReverseOpacityBinding" => (
                "ReverseBindingPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ReverseBindingPage"
                             Title="Reverse binding">
                    <VerticalStackLayout>
                        <Label x:Name="label" Text="TEXT" />
                        <Slider x:Name="slider"
                                Value="{Binding Source={x:Reference label}, Path=Opacity}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class ReverseBindingPage { }\n"),

            "SwitchBoolConverter" => (
                "SwitchIndicatorsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.SwitchIndicatorsPage"
                             Title="Switch indicators">
                    <ContentPage.Resources>
                        <Color x:Key="YesText">#15803D</Color>
                        <Color x:Key="NoText">#E11D48</Color>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Switch x:Name="switch1" />
                        <Label FontSize="18">
                            <Label.Text>
                                <Binding Source="{x:Reference switch1}" Path="IsToggled">
                                    <Binding.Converter>
                                        <local:BoolToObjectConverter TrueObject="Of course!" FalseObject="No way!" />
                                    </Binding.Converter>
                                </Binding>
                            </Label.Text>
                        </Label>
                        <Switch x:Name="switch2" />
                        <Label>
                            <Label.TextColor>
                                <Binding Source="{x:Reference switch2}" Path="IsToggled">
                                    <Binding.Converter>
                                        <local:BoolToObjectConverter TrueObject="{StaticResource YesText}" FalseObject="{StaticResource NoText}" />
                                    </Binding.Converter>
                                </Binding>
                            </Label.TextColor>
                        </Label>
                        <Switch x:Name="switch3" />
                        <Label>
                            <Label.Style>
                                <Binding Source="{x:Reference switch3}" Path="IsToggled">
                                    <Binding.Converter>
                                        <local:BoolToObjectConverter>
                                            <local:BoolToObjectConverter.TrueObject>
                                                <Style TargetType="Label">
                                                    <Setter Property="Text" Value="Indubitably!" />
                                                <Setter Property="FontFamily" Value="InterBoldItalic" />
                                                <Setter Property="FontAttributes" Value="Italic, Bold" />
                                                </Style>
                                            </local:BoolToObjectConverter.TrueObject>
                                            <local:BoolToObjectConverter.FalseObject>
                                                <Style TargetType="Label">
                                                    <Setter Property="Text" Value="Maybe later" />
                                                    <Setter Property="FontFamily" Value="InterRegular" />
                                                    <Setter Property="FontAttributes" Value="None" />
                                                </Style>
                                            </local:BoolToObjectConverter.FalseObject>
                                        </local:BoolToObjectConverter>
                                    </Binding.Converter>
                                </Binding>
                            </Label.Style>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic class BoolToObjectConverter { }\n"),

            "BindingNullFallback" => (
                "MonkeysPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MonkeysPage"
                             Title="Monkeys"
                             x:DataType="local:MonkeysViewModel">
                    <ContentPage.Resources>
                        <x:String x:Key="fallbackImageUrl">red_question_mark.png</x:String>
                        <x:String x:Key="locationUnknown">Location unknown</x:String>
                        <x:String x:Key="populationUnknown">Population size unknown</x:String>
                    </ContentPage.Resources>
                    <CollectionView ItemsSource="{Binding Monkeys}"
                                    SelectionMode="Single"
                                    SelectionChanged="OnCollectionViewSelectionChanged">
                        <CollectionView.ItemTemplate>
                            <DataTemplate>
                                <VerticalStackLayout>
                                    <Image Source="{Binding ImageUrl, TargetNullValue={StaticResource fallbackImageUrl}}" />
                                    <Label Text="{Binding Name}" />
                                    <Label Text="{Binding Location, TargetNullValue={StaticResource locationUnknown}}" />
                                </VerticalStackLayout>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                public class Monkey { public string Name { get; set; } public string Location { get; set; } public string ImageUrl { get; set; } }
                public class MonkeysViewModel
                {
                    public System.Collections.Generic.List<Monkey> Monkeys { get; } = new()
                    {
                        new Monkey { Name = "Baboon", Location = "Africa & Asia", ImageUrl = "monkey_face.png" }
                    };
                }
                public partial class MonkeysPage
                {
                    async void OnCollectionViewSelectionChanged(object sender, SelectionChangedEventArgs e)
                    {
                        var page = new MonkeyDetailsPage();
                        await Navigation.PushAsync(page);
                    }
                }
                public class MonkeyDetailsPage : ContentPage { }
                """),

            "NamedColorStaticList" => (
                "CompiledColorListPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.CompiledColorListPage"
                             Title="Compiled color list">
                    <Grid>
                        <CollectionView x:Name="colorCollectionView"
                                        SelectionMode="Single"
                                        ItemsSource="{x:Static local:NamedColor.All}">
                            <CollectionView.ItemTemplate>
                                <DataTemplate>
                                    <Label Text="{Binding FriendlyName}" />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                        </CollectionView>
                        <BoxView BindingContext="{Binding Source={x:Reference colorCollectionView}, Path=SelectedItem}"
                                 Color="{Binding Color}" />
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic class NamedColor { public static object All { get; } = null!; public string FriendlyName { get; set; } public string Color { get; set; } }\n"),

            "RgbColorSelector" => (
                "RgbColorSelectorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.RgbColorSelectorPage"
                             x:DataType="local:RgbColorViewModel"
                             Title="RGB color selector">
                    <ContentPage.BindingContext>
                        <local:RgbColorViewModel Color="Gray" />
                    </ContentPage.BindingContext>
                    <ContentPage.Resources>
                        <local:FloatToIntConverter x:Key="floatToInt" />
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <BoxView Color="{Binding Color}" HeightRequest="160" CornerRadius="16" />
                        <Label Text="{Binding Name}" />
                        <Slider Value="{Binding Red}" />
                        <Label Text="{Binding Red, Converter={StaticResource floatToInt}, ConverterParameter=255, StringFormat='Red = {0:X2}'}" />
                        <Slider Value="{Binding Green}" />
                        <Label Text="{Binding Green, Converter={StaticResource floatToInt}, ConverterParameter=255, StringFormat='Green = {0:X2}'}" />
                        <Slider Value="{Binding Blue}" />
                        <Label>
                            <Label.Text>
                                <Binding Path="Blue" StringFormat="Blue = {0:X2}" Converter="{StaticResource floatToInt}">
                                    <Binding.ConverterParameter>
                                        <x:Single>255</x:Single>
                                    </Binding.ConverterParameter>
                                </Binding>
                            </Label.Text>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic class RgbColorViewModel { public string Color { get; set; } public string Name { get; set; } public float Red { get; set; } public float Green { get; set; } public float Blue { get; set; } }\npublic class FloatToIntConverter { }\n"),

            "AnimationsHome" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:models="clr-namespace:Test.Models"
                             x:Class="Test.MainPage"
                             x:DataType="local:MainPage"
                             Title="Animations">
                    <ScrollView>
                        <VerticalStackLayout Padding="20" Spacing="10">
                            <Border StrokeThickness="0" StrokeShape="RoundRectangle 28" Padding="0">
                                <Border.Background>
                                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                                        <GradientStop Color="#4521C2" Offset="0" />
                                        <GradientStop Color="#2563EB" Offset="1" />
                                    </LinearGradientBrush>
                                </Border.Background>
                                <Grid>
                                    <Ellipse Fill="#1AFFFFFF" WidthRequest="240" HeightRequest="240" />
                                    <Label Text="Animations" TextColor="White" FontSize="28" />
                                </Grid>
                            </Border>
                            <Label Text="Demos" />
                            <VerticalStackLayout BindableLayout.ItemsSource="{Binding Demos}" Spacing="10">
                                <BindableLayout.ItemTemplate>
                                    <DataTemplate x:DataType="models:DemoInfo">
                                        <Border>
                                            <Label Text="{Binding Title}" />
                                        </Border>
                                    </DataTemplate>
                                </BindableLayout.ItemTemplate>
                            </VerticalStackLayout>
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Windows.Input;
                using Test.Models;
                public partial class MainPage
                {
                    public MainPage() { BindingContext = this; }
                    public IReadOnlyList<DemoInfo> Demos { get; } =
                    [
                        new("Fade", "FadeToAsync animates Opacity", "x", typeof(FadePage)),
                        new("Easings", "Built-in and custom Easing functions", "y", typeof(EasingsPage)),
                    ];
                    public ICommand NavigateCommand { get; } = new Command<Type>(_ => { });
                }
                public class FadePage : ContentPage { }
                public class EasingsPage : ContentPage { }
                namespace Test.Models;
                public record DemoInfo(string Title, string Description, string Glyph, Type PageType);
                """),

            "FadeToAsync" => (
                "FadePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.FadePage"
                             Title="Fade">
                    <VerticalStackLayout Padding="20" Spacing="16">
                        <Border Style="{StaticResource DemoSurface}">
                            <Grid RowDefinitions="*,Auto" RowSpacing="16">
                                <Ellipse Fill="{StaticResource StageGlow}"
                                         WidthRequest="260"
                                         HeightRequest="260"
                                         HorizontalOptions="Center"
                                         VerticalOptions="Center" />
                                <Image x:Name="BotImg" Source="ghost.png" HeightRequest="160"
                                       HorizontalOptions="Center" VerticalOptions="Center" />
                                <Button Grid.Row="1" Text="Say goodbye" Clicked="OnClickedAsync" />
                            </Grid>
                        </Border>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class FadePage : ContentPage
                {
                    public FadePage() { InitializeComponent(); }
                    private async void OnClickedAsync(object sender, EventArgs e)
                    {
                        await BotImg.FadeToAsync(0);
                        await Task.Delay(1000);
                        await BotImg.FadeToAsync(1);
                    }
                }
                """),

            "RotateToAsync" => (
                "RotatePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.RotatePage"
                             Title="Rotate">
                    <VerticalStackLayout Padding="20" Spacing="16">
                        <Border Style="{StaticResource DemoSurface}">
                            <Grid RowDefinitions="*,Auto" RowSpacing="16">
                                <Ellipse Fill="{StaticResource StageGlow}"
                                         WidthRequest="260" HeightRequest="260"
                                         HorizontalOptions="Center" VerticalOptions="Center" />
                                <Image x:Name="BotImg" Source="dotnet_bot.png" HeightRequest="140"
                                       HorizontalOptions="Center" VerticalOptions="Center" />
                                <Button Grid.Row="1" Text="Flip" Clicked="OnClickedAsync" />
                            </Grid>
                        </Border>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class RotatePage : ContentPage
                {
                    public RotatePage() { InitializeComponent(); }
                    private async void OnClickedAsync(object sender, EventArgs e)
                    {
                        await Task.WhenAny(
                            BotImg.RotateToAsync(360, 500, Easing.CubicInOut),
                            BotImg.TranslateToAsync(0, -50, 250, Easing.CubicInOut));
                        await BotImg.TranslateToAsync(0, 0, 250, Easing.CubicInOut);
                        BotImg.Rotation = 0;
                    }
                }
                """),

            "ColorTo" => (
                "CustomAnimationPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.CustomAnimationPage"
                             Title="Custom animation"
                             BackgroundColor="#F6F5FA">
                    <VerticalStackLayout Padding="20" Spacing="16">
                        <Border Background="Transparent">
                            <VerticalStackLayout Spacing="16">
                                <Image Source="dotnet_bot.png" HeightRequest="140"
                                       HorizontalOptions="Center" />
                                <Button Text="Change the mood" Clicked="OnClickedAsync" />
                            </VerticalStackLayout>
                        </Border>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class CustomAnimationPage : ContentPage
                {
                    public CustomAnimationPage() { InitializeComponent(); }
                    private async void OnClickedAsync(object sender, EventArgs e)
                    {
                        Color bgColor = this.BackgroundColor;
                        await this.ColorTo(bgColor, GetRandomColour(), c => this.BackgroundColor = c);
                    }
                    private static readonly Random rand = new Random();
                    private Color GetRandomColour()
                        => Color.FromRgb(rand.Next(256), rand.Next(256), rand.Next(256));
                }
                """),

            "BugBoard" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MainPage"
                             Title="BugSweeper">
                    <Grid RowDefinitions="Auto,Auto,*,Auto" RowSpacing="14" Padding="20">
                        <Label HorizontalTextAlignment="Center">
                            <Label.FormattedText>
                                <FormattedString>
                                    <Span Text="Tap" />
                                    <Span Text=" to flag or unflag a potential bug." />
                                </FormattedString>
                            </Label.FormattedText>
                        </Label>
                        <HorizontalStackLayout Grid.Row="1">
                            <Label>
                                <Label.FormattedText>
                                    <FormattedString>
                                        <Span Text="{Binding FlaggedTileCount, StringFormat='{0}'}"
                                              BindingContext="{x:Reference board}" />
                                        <Span Text="{Binding BugCount, StringFormat=' / {0} bugs'}"
                                              BindingContext="{x:Reference board}" />
                                    </FormattedString>
                                </Label.FormattedText>
                            </Label>
                            <Label Text="0:00" />
                        </HorizontalStackLayout>
                        <Grid Grid.Row="2">
                            <local:Board x:Name="board" />
                            <HorizontalStackLayout x:Name="congratulationsText">
                                <Label Text="C" />
                                <Label Text="O" />
                            </HorizontalStackLayout>
                            <HorizontalStackLayout x:Name="consolationText">
                                <Label Text="T" />
                                <Label Text="O" />
                                <Label Text="O" />
                            </HorizontalStackLayout>
                            <Button x:Name="playAgainButton"
                                    Text="Play another game?"
                                    Clicked="OnplayAgainButtonClicked" />
                        </Grid>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MainPage : ContentPage
                {
                    public MainPage() { InitializeComponent(); }
                    void OnplayAgainButtonClicked(object sender, object e) { }
                }
                public class Board : AbsoluteLayout
                {
                    public int FlaggedTileCount { get; set; }
                    public int BugCount => 10;
                }
                """),

            "LifeBoard" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="GameOfLife.MainPage"
                             Title="Game of Life">
                    <Grid RowDefinitions="Auto,*,Auto" Padding="20">
                        <Label Text="Game of Life" />
                        <Border Grid.Row="1">
                            <AbsoluteLayout x:Name="absoluteLayout" />
                        </Border>
                        <Grid Grid.Row="2" ColumnDefinitions="*,*,*">
                            <Button x:Name="runButton" Text="Run!" Clicked="OnRunButtonClicked" />
                            <Button Grid.Column="1" Text="Clear" Clicked="OnClearButtonClicked" />
                            <Button Grid.Column="2" Text="About" Clicked="OnAboutButtonClicked" />
                        </Grid>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace GameOfLife;
                public partial class MainPage : ContentPage
                {
                    public MainPage() { InitializeComponent(); }
                    void OnRunButtonClicked(object sender, object e) { }
                    void OnClearButtonClicked(object sender, object e) { }
                    void OnAboutButtonClicked(object sender, object e) { }
                }
                """),

            "TypewriterChrome" => (
                "TypewriterChromePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.TypewriterChromePage">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <Style x:Key="Overline" TargetType="Label">
                                <Setter Property="FontFamily" Value="SpecialElite" />
                                <Setter Property="FontSize" Value="13" />
                                <Setter Property="CharacterSpacing" Value="2" />
                                <Setter Property="TextColor" Value="#B3261E" />
                            </Style>
                            <Style x:Key="TypedEntry" TargetType="Entry">
                                <Setter Property="FontFamily" Value="SpecialElite" />
                                <Setter Property="FontSize" Value="20" />
                                <Setter Property="CharacterSpacing" Value="1" />
                                <Setter Property="PlaceholderColor" Value="#B3A68F" />
                                <Setter Property="TextColor" Value="#2A2118" />
                            </Style>
                            <Style x:Key="Tape" TargetType="Border">
                                <Setter Property="Stroke" Value="#B3261E" />
                                <Setter Property="StrokeThickness" Value="1.5" />
                                <Setter Property="StrokeDashArray" Value="5,4" />
                            </Style>
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout Spacing="14" Padding="20">
                        <Image Source="joker.png" WidthRequest="60" HeightRequest="60" Rotation="-8" />
                        <Label Text="A POCKET CIPHER" Style="{StaticResource Overline}" />
                        <Entry Placeholder="Key" Style="{StaticResource TypedEntry}" />
                        <Border Style="{StaticResource Tape}" Padding="16">
                            <Label Text="RESULT" />
                        </Border>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class TypewriterChromePage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "RecipeCategoryChrome" => (
                "RecipeCategoryChromePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.RecipeCategoryChromePage">
                    <ContentPage.Resources>
                        <ResourceDictionary>
                            <Style x:Key="RecipeCategoryButtonStyle" TargetType="Button">
                                <Setter Property="TextColor" Value="{AppThemeBinding Dark=White, Light=#176515}" />
                                <Setter Property="BackgroundColor" Value="{AppThemeBinding Dark=#2A2A2A, Light=#F7F7F7}" />
                                <Setter Property="ContentLayout" Value="Top,0" />
                                <Setter Property="FontAttributes" Value="Bold" />
                                <Setter Property="Padding" Value="5,15" />
                                <Setter Property="FontSize" Value="24" />
                                <Setter Property="MinimumWidthRequest" Value="150" />
                            </Style>
                            <Style TargetType="SearchBar">
                                <Setter Property="PlaceholderColor" Value="{AppThemeBinding Dark=LightGray, Light=#176515}" />
                                <Setter Property="FontSize" Value="14" />
                            </Style>
                        </ResourceDictionary>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <SearchBar Placeholder="Search recipes" />
                        <Button Text="Breakfast" ImageSource="breakfast.png" Style="{StaticResource RecipeCategoryButtonStyle}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class RecipeCategoryChromePage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "FlyoutDetailToolbar" => (
                "MainView",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <FlyoutPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                            xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                            xmlns:views="clr-namespace:Test"
                            x:Class="Test.MainView">
                    <FlyoutPage.Flyout>
                        <views:MenuView />
                    </FlyoutPage.Flyout>
                    <FlyoutPage.Detail>
                        <ContentPage BackgroundColor="Transparent" />
                    </FlyoutPage.Detail>
                </FlyoutPage>
                """,
                """
                namespace Test;
                public class MainViewModel {
                    public System.Threading.Tasks.Task InitializeAsync() =>
                        NavigationService.NavigateToAsync<HomeViewModel>();
                }
                public class HomeViewModel {
                    public System.Windows.Input.ICommand OpenDoorCommand { get; } = null!;
                }
                public static class NavigationService {
                    public static System.Threading.Tasks.Task NavigateToAsync<T>() =>
                        System.Threading.Tasks.Task.CompletedTask;
                }
                """),

            "MicrochartsGaugeCharts" => (
                "HomeChartPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:microcharts="clr-namespace:Microcharts.Maui"
                             x:Class="Test.HomeChartPage">
                    <Grid>
                        <microcharts:ChartView Chart="{Binding TemperatureChart}" />
                        <microcharts:ChartView Chart="{Binding LightChart}" />
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public class Chart { }
                public class TemperatureChart : Chart { }
                public class LightChart : Chart { }
                public class HomeChartViewModel {
                    public Chart TemperatureChart { get; set; } = new TemperatureChart();
                    public Chart LightChart { get; set; } = new LightChart();
                }
                """),

            "DoughnutChart" => (
                "DoughnutChartPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:chart="clr-namespace:Syncfusion.Maui.Toolkit.Charts;assembly=Syncfusion.Maui.Toolkit"
                             x:Class="Test.DoughnutChartPage">
                    <chart:SfCircularChart HeightRequest="250">
                        <chart:DoughnutSeries ItemsSource="{Binding TodoCategoryData}" />
                    </chart:SfCircularChart>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class DoughnutChartPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ImageAspectFill" => (
                "ImageAspectFillPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ImageAspectFillPage">
                    <Image Source="https://example.com/recipe.jpg" Aspect="AspectFill" HeightRequest="220" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class ImageAspectFillPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "LoginFlowLook" => (
                "LoginPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.LoginPage"
                             Title="Login">
                    <ScrollView>
                        <Grid Style="{StaticResource DemoLayout}" RowDefinitions="Auto,Auto">
                            <VerticalStackLayout>
                                <Label Text="NavigationPage · InsertPageBefore" Style="{StaticResource Eyebrow}" />
                                <Label Text="Login" Style="{StaticResource Title1}" />
                            </VerticalStackLayout>
                            <VerticalStackLayout Grid.Row="1">
                                <Label Text="Username" Style="{StaticResource SectionHeader}" />
                                <Entry x:Name="usernameEntry" Placeholder="username" />
                                <Label Text="Password" Style="{StaticResource SectionHeader}" />
                                <Entry x:Name="passwordEntry" IsPassword="true" Placeholder="password" />
                                <Grid ColumnDefinitions="Auto,*" ColumnSpacing="12">
                                    <Label Text="{x:Static local:MaterialIcons.Key}"
                                           Style="{StaticResource Icon}" />
                                    <Label Grid.Column="1">
                                        <Label.FormattedText>
                                            <FormattedString>
                                                <Span Text="Demo account: " />
                                                <Span Text="{x:Static local:Constants.Username}" />
                                                <Span Text=" / " />
                                                <Span Text="{x:Static local:Constants.Password}" />
                                            </FormattedString>
                                        </Label.FormattedText>
                                    </Label>
                                </Grid>
                            </VerticalStackLayout>
                        </Grid>
                    </ScrollView>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class LoginPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "VerticalOptionsCenter" => (
                "CenterPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.CenterPage">
                    <Label Text="Hi" VerticalOptions="Center" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class CenterPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "AutoStarAutoGridRow" => (
                "RowPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.RowPage"
                             x:DataType="local:RowPageViewModel">
                    <Grid ColumnDefinitions="Auto,*,Auto"
                          ColumnSpacing="14"
                          Padding="20,5">
                        <Border WidthRequest="44" HeightRequest="44" />
                        <VerticalStackLayout Grid.Column="1" Spacing="2" VerticalOptions="Center">
                            <Label Text="{Binding Name}" />
                            <Label Text="{Binding Occupation}" />
                        </VerticalStackLayout>
                        <Label Grid.Column="2" Text=">" VerticalOptions="Center" />
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public class RowPageViewModel
                {
                    public string Name { get; set; } = "Jane Doe";
                    public string Occupation { get; set; } = "Developer";
                }
                """),

            "GridMixedTracks" => (
                "GridDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.GridDemoPage"
                             Title="Grid">
                    <Border Padding="12">
                        <Grid RowSpacing="8" ColumnSpacing="8">
                            <Grid.RowDefinitions>
                                <RowDefinition Height="Auto" />
                                <RowDefinition Height="*" />
                                <RowDefinition Height="100" />
                            </Grid.RowDefinitions>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="Auto" />
                                <ColumnDefinition Width="*" />
                                <ColumnDefinition Width="100" />
                            </Grid.ColumnDefinitions>
                            <Label Text="Autosized cell"
                                   Grid.Column="0" Grid.Row="0"
                                   TextColor="White"
                                   Background="#1D4ED8"
                                   Padding="8" />
                            <BoxView Color="#0284C7"
                                     Grid.Column="1" Grid.Row="0"
                                     HeightRequest="0" />
                            <BoxView Color="#7C5CFF"
                                     Grid.Column="0" Grid.Row="1" />
                            <Label Text="Leftover space"
                                   Grid.Column="1" Grid.Row="1"
                                   TextColor="White"
                                   Background="#5B21B6"
                                   HorizontalTextAlignment="Center"
                                   VerticalTextAlignment="Center" />
                            <Label Text="Span two rows (or more if you want)"
                                   Grid.Column="2" Grid.Row="0" Grid.RowSpan="2"
                                   TextColor="White"
                                   Background="#0F766E"
                                   Padding="8"
                                   HorizontalTextAlignment="Center"
                                   VerticalTextAlignment="Center" />
                            <Label Text="Span 2 columns"
                                   Grid.Column="0" Grid.ColumnSpan="2" Grid.Row="2"
                                   TextColor="White"
                                   Background="#BE123C"
                                   HorizontalTextAlignment="Center"
                                   VerticalTextAlignment="Center" />
                            <Label Text="Fixed 100x100"
                                   Grid.Column="2" Grid.Row="2"
                                   TextColor="White"
                                   Background="#BE185D"
                                   HorizontalTextAlignment="Center"
                                   VerticalTextAlignment="Center" />
                        </Grid>
                    </Border>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class GridDemoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "LabelColorResourceName" => (
                "ColorNamePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ColorNamePage"
                             Title="Colors">
                    <HorizontalStackLayout Spacing="10">
                        <BoxView Color="{StaticResource Green}"
                                 HeightRequest="30"
                                 WidthRequest="30" />
                        <Label Text="Green" FontSize="20" />
                        <BoxView Color="{StaticResource Blue}"
                                 HeightRequest="30"
                                 WidthRequest="30" />
                        <Label Text="Blue" FontSize="20" />
                    </HorizontalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class ColorNamePage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ButtonClickCounter" => (
                "ButtonDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ButtonDemoPage"
                             Title="Button">
                    <VerticalStackLayout Spacing="20">
                        <Button Text="Click Me!" Clicked="OnButtonClicked" />
                        <Label x:Name="label" Text="0 button clicks" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System;
                using Microsoft.Maui.Controls;
                public partial class ButtonDemoPage : ContentPage
                {
                    static int clickTotal;
                    public ButtonDemoPage() { InitializeComponent(); }
                    void OnButtonClicked(object sender, EventArgs e)
                    {
                        clickTotal += 1;
                        label.Text = String.Format("{0} button click{1}",
                            clickTotal, clickTotal == 1 ? "" : "s");
                    }
                }
                """),

            "EditorMultiline" => (
                "EditorDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.EditorDemoPage"
                             Title="Editor">
                    <Editor Placeholder="Type as many lines as you like." />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class EditorDemoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ImageButtonClickCounter" => (
                "ImageButtonDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ImageButtonDemoPage"
                             Title="ImageButton">
                    <VerticalStackLayout Spacing="20">
                        <ImageButton Source="dotnet_bot.png"
                                     HeightRequest="160"
                                     HorizontalOptions="Center"
                                     Clicked="OnImageButtonClicked" />
                        <Label x:Name="label" Text="0 ImageButton clicks" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System;
                using Microsoft.Maui.Controls;
                public partial class ImageButtonDemoPage : ContentPage
                {
                    int clickTotal;
                    public ImageButtonDemoPage() { InitializeComponent(); }
                    void OnImageButtonClicked(object sender, EventArgs e)
                    {
                        clickTotal += 1;
                        label.Text = String.Format("{0} ImageButton click{1}",
                            clickTotal, clickTotal == 1 ? "" : "s");
                    }
                }
                """),

            "PickerColorItems" => (
                "PickerDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.PickerDemoPage"
                             Title="Picker">
                    <VerticalStackLayout Spacing="20">
                        <Picker Title="Color" SelectedIndexChanged="OnPickerSelectedIndexChanged">
                            <Picker.Items>
                                <x:String>Aqua</x:String>
                                <x:String>Black</x:String>
                                <x:String>Blue</x:String>
                                <x:String>Fuchsia</x:String>
                                <x:String>Gray</x:String>
                                <x:String>Green</x:String>
                                <x:String>Lime</x:String>
                                <x:String>Maroon</x:String>
                                <x:String>Navy</x:String>
                                <x:String>Olive</x:String>
                                <x:String>Purple</x:String>
                                <x:String>Red</x:String>
                                <x:String>Silver</x:String>
                                <x:String>Teal</x:String>
                                <x:String>White</x:String>
                                <x:String>Yellow</x:String>
                            </Picker.Items>
                        </Picker>
                        <BoxView x:Name="boxView"
                                 CornerRadius="24"
                                 WidthRequest="150"
                                 HeightRequest="150"
                                 HorizontalOptions="Center" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System;
                using Microsoft.Maui.Controls;
                public partial class PickerDemoPage : ContentPage
                {
                    public PickerDemoPage() { InitializeComponent(); }
                    void OnPickerSelectedIndexChanged(object sender, EventArgs e) { }
                }
                """),

            "RadioButtonChoiceLabels" => (
                "RadioButtonDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.RadioButtonDemoPage"
                             Title="RadioButton">
                    <VerticalStackLayout Spacing="20">
                        <RadioButton Content="Red" GroupName="colors"
                                     CheckedChanged="OnColorsRadioButtonCheckedChanged" />
                        <RadioButton Content="Green" GroupName="colors"
                                     CheckedChanged="OnColorsRadioButtonCheckedChanged" />
                        <Label x:Name="colorLabel" Text="You have chosen:" />
                        <RadioButton Content="Apple" GroupName="fruits"
                                     CheckedChanged="OnFruitsRadioButtonCheckedChanged" />
                        <RadioButton Content="Banana" GroupName="fruits"
                                     CheckedChanged="OnFruitsRadioButtonCheckedChanged" />
                        <Label x:Name="fruitLabel" Text="You have chosen:" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class RadioButtonDemoPage : ContentPage
                {
                    public RadioButtonDemoPage() { InitializeComponent(); }
                    void OnColorsRadioButtonCheckedChanged(object sender, CheckedChangedEventArgs e)
                    {
                        var button = sender as RadioButton;
                        colorLabel.Text = $"You have chosen: {button.Content}";
                    }
                    void OnFruitsRadioButtonCheckedChanged(object sender, CheckedChangedEventArgs e)
                    {
                        var button = sender as RadioButton;
                        fruitLabel.Text = $"You have chosen: {button.Content}";
                    }
                }
                """),

            "SearchBarPropertySearch" => (
                "SearchBarDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.SearchBarDemoPage"
                             Title="SearchBar">
                    <VerticalStackLayout>
                        <SearchBar Placeholder=".NET MAUI property"
                                   SearchButtonPressed="OnSearchBarButtonPressed" />
                        <Label x:Name="resultsLabel"
                               Text="Results appear here. Try searching for Color or Margin." />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class SearchBarDemoPage : ContentPage
                {
                    public SearchBarDemoPage() { InitializeComponent(); }
                    void OnSearchBarButtonPressed(object sender, EventArgs args)
                    {
                        resultsLabel.Text = "No .NET MAUI properties with the name of X were found";
                    }
                }
                """),

            "SliderValueLabel" => (
                "SliderDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.SliderDemoPage"
                             Title="Slider">
                    <VerticalStackLayout Spacing="16">
                        <Slider x:Name="slider" Minimum="0" Maximum="100" />
                        <Label x:DataType="Slider"
                               Text="{Binding Source={x:Reference slider}, Path=Value, StringFormat='Slider value is {0:F1}'}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class SliderDemoPage : ContentPage
                {
                    public SliderDemoPage() { InitializeComponent(); }
                }
                """),

            "StepperValueLabel" => (
                "StepperDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.StepperDemoPage"
                             Title="Stepper">
                    <VerticalStackLayout Spacing="16">
                        <Stepper x:Name="stepper"
                                 Minimum="0"
                                 Maximum="10"
                                 Increment="0.1" />
                        <Label x:DataType="Stepper"
                               Text="{Binding Source={x:Reference stepper}, Path=Value, StringFormat='Stepper value is {0:F1}'}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class StepperDemoPage : ContentPage
                {
                    public StepperDemoPage() { InitializeComponent(); }
                }
                """),

            "SwitchIsToggledLabel" => (
                "SwitchDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.SwitchDemoPage"
                             Title="Switch">
                    <VerticalStackLayout Spacing="12">
                        <Switch x:Name="switch" />
                        <Label Text="Switch is now False">
                            <Label.Triggers>
                                <DataTrigger x:DataType="Switch"
                                             TargetType="Label"
                                             Binding="{Binding Source={x:Reference switch}, Path=IsToggled}"
                                             Value="True">
                                    <Setter Property="Text" Value="Switch is now True" />
                                </DataTrigger>
                            </Label.Triggers>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class SwitchDemoPage : ContentPage
                {
                    public SwitchDemoPage() { InitializeComponent(); }
                }
                """),

            "CheckBoxIsCheckedLabel" => (
                "CheckBoxPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.CheckBoxPage"
                             Title="CheckBox">
                    <VerticalStackLayout Spacing="12">
                        <CheckBox x:Name="checkbox" HorizontalOptions="Center" />
                        <Label Text="CheckBox is now False" HorizontalOptions="Center">
                            <Label.Triggers>
                                <DataTrigger x:DataType="CheckBox"
                                             TargetType="Label"
                                             Binding="{Binding Source={x:Reference checkbox}, Path=IsChecked}"
                                             Value="True">
                                    <Setter Property="Text" Value="CheckBox is now True" />
                                </DataTrigger>
                            </Label.Triggers>
                        </Label>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class CheckBoxPage : ContentPage
                {
                    public CheckBoxPage() { InitializeComponent(); }
                }
                """),

            "DatePickerUnboundFormat" => (
                "DatePickerDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.DatePickerDemoPage"
                             Title="DatePicker">
                    <VerticalStackLayout Spacing="4">
                        <Label Text="Date" />
                        <DatePicker Format="D" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class DatePickerDemoPage : ContentPage
                {
                    public DatePickerDemoPage() { InitializeComponent(); }
                }
                """),

            "TimePickerUnboundFormat" => (
                "TimePickerDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.TimePickerDemoPage"
                             Title="TimePicker">
                    <VerticalStackLayout Spacing="4">
                        <Label Text="Time" />
                        <TimePicker Format="T" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class TimePickerDemoPage : ContentPage
                {
                    public TimePickerDemoPage() { InitializeComponent(); }
                }
                """),

            "ActivityIndicatorRunningSwitch" => (
                "ActivityIndicatorDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ActivityIndicatorDemoPage"
                             Title="ActivityIndicator">
                    <VerticalStackLayout Spacing="20">
                        <ActivityIndicator x:DataType="Switch"
                                           IsRunning="{Binding Source={x:Reference runningSwitch}, Path=IsToggled}"
                                           HorizontalOptions="Center" />
                        <HorizontalStackLayout Spacing="12"
                                               HorizontalOptions="Center">
                            <Label Text="IsRunning"
                                   VerticalOptions="Center" />
                            <Switch x:Name="runningSwitch"
                                    IsToggled="True"
                                    SemanticProperties.Description="Run the activity indicator" />
                        </HorizontalStackLayout>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class ActivityIndicatorDemoPage : ContentPage
                {
                    public ActivityIndicatorDemoPage() { InitializeComponent(); }
                }
                """),

            "ProgressBarTimerDemo" => (
                "ProgressBarDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ProgressBarDemoPage"
                             Title="ProgressBar">
                    <VerticalStackLayout Spacing="16">
                        <ProgressBar x:Name="progressBar" />
                        <Label x:DataType="ProgressBar"
                               Text="{Binding Source={x:Reference progressBar}, Path=Progress, StringFormat='{0:P0} complete'}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                using Microsoft.Maui.Dispatching;
                public partial class ProgressBarDemoPage : ContentPage
                {
                    IDispatcherTimer timer;
                    public ProgressBarDemoPage() { InitializeComponent(); }
                    protected override void OnAppearing()
                    {
                        base.OnAppearing();
                        timer = Dispatcher.CreateTimer();
                        timer.Interval = TimeSpan.FromSeconds(0.1);
                        timer.Tick += OnTimerTick;
                        timer.Start();
                    }
                    void OnTimerTick(object sender, EventArgs e)
                    {
                        progressBar.Progress += 0.01;
                        if (progressBar.Progress == 1)
                            timer.Stop();
                    }
                }
                """),

            "CarouselAnimalCards" => (
                "CarouselViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:models="clr-namespace:Test"
                             x:Class="Test.CarouselViewDemoPage"
                             Title="CarouselView"
                             x:DataType="models:CarouselViewDemoPage">
                    <CarouselView ItemsSource="{Binding Animals}"
                                  PeekAreaInsets="28"
                                  Margin="-20,0">
                        <CarouselView.ItemTemplate>
                            <DataTemplate x:DataType="models:Animal">
                                <Border Padding="0" Margin="6,0">
                                    <VerticalStackLayout Spacing="6" Padding="20">
                                        <Image Source="{Binding Image}" HeightRequest="128" WidthRequest="128" />
                                        <Label Text="{Binding Name}" />
                                        <Label Text="{Binding Location}" />
                                        <Label Text="{Binding Details}" />
                                    </VerticalStackLayout>
                                </Border>
                            </DataTemplate>
                        </CarouselView.ItemTemplate>
                    </CarouselView>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public class Animal
                {
                    public string Name { get; init; } = "";
                    public string Location { get; init; } = "";
                    public string Details { get; init; } = "";
                    public string Image { get; init; } = "";
                }
                public static class AnimalData
                {
                    public static Animal[] All { get; } =
                    [
                        new() { Name = "Monkey", Location = "Africa", Image = "monkey.png",
                            Details = "There are more than 260 species of monkeys." },
                    ];
                }
                public partial class CarouselViewDemoPage : ContentPage
                {
                    public IReadOnlyList<Animal> Animals { get; } = AnimalData.All;
                    public CarouselViewDemoPage() { InitializeComponent(); BindingContext = this; }
                }
                """),

            "CollectionViewGridSpan" => (
                "CollectionViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:models="clr-namespace:Test"
                             x:Class="Test.CollectionViewDemoPage"
                             Title="CollectionView"
                             x:DataType="models:CollectionViewDemoPage">
                    <CollectionView ItemsSource="{Binding Animals}">
                        <CollectionView.ItemsLayout>
                            <GridItemsLayout Orientation="Vertical"
                                             Span="2"
                                             VerticalItemSpacing="12"
                                             HorizontalItemSpacing="12" />
                        </CollectionView.ItemsLayout>
                        <CollectionView.ItemTemplate>
                            <DataTemplate x:DataType="models:Animal">
                                <Border Padding="0">
                                    <VerticalStackLayout>
                                        <Image Source="{Binding Image}" HeightRequest="80" WidthRequest="80" />
                                        <Label Text="{Binding Name}" />
                                        <Label Text="{Binding Location}" />
                                    </VerticalStackLayout>
                                </Border>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public class Animal
                {
                    public string Name { get; init; } = "";
                    public string Location { get; init; } = "";
                    public string Details { get; init; } = "";
                    public string Image { get; init; } = "";
                }
                public static class AnimalData
                {
                    public static Animal[] All { get; } =
                    [
                        new() { Name = "Monkey", Location = "Africa", Image = "monkey.png", Details = "Monkeys." },
                        new() { Name = "Gorilla", Location = "Africa", Image = "gorilla.png", Details = "Gorillas." },
                    ];
                }
                public partial class CollectionViewDemoPage : ContentPage
                {
                    public IReadOnlyList<Animal> Animals { get; } = AnimalData.All;
                    public CollectionViewDemoPage() { InitializeComponent(); BindingContext = this; }
                }
                """),

            "IndicatorCarouselDemo" => (
                "IndicatorViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:models="clr-namespace:Test"
                             x:Class="Test.IndicatorViewDemoPage"
                             Title="IndicatorView"
                             x:DataType="models:IndicatorViewDemoPage">
                    <VerticalStackLayout>
                        <CarouselView ItemsSource="{Binding Animals}"
                                      IndicatorView="indicatorView"
                                      HeightRequest="440">
                            <CarouselView.ItemTemplate>
                                <DataTemplate x:DataType="models:Animal">
                                    <Border>
                                        <Label Text="{Binding Name}" />
                                    </Border>
                                </DataTemplate>
                            </CarouselView.ItemTemplate>
                        </CarouselView>
                        <IndicatorView x:Name="indicatorView"
                                       IndicatorSize="8"
                                       MaximumVisible="12"
                                       HorizontalOptions="Center" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public class Animal
                {
                    public string Name { get; init; } = "";
                    public string Location { get; init; } = "";
                    public string Details { get; init; } = "";
                    public string Image { get; init; } = "";
                }
                public static class AnimalData
                {
                    public static Animal[] All { get; } =
                    [
                        new() { Name = "Monkey", Location = "Africa", Image = "monkey.png", Details = "Monkeys." },
                        new() { Name = "Gorilla", Location = "Africa", Image = "gorilla.png", Details = "Gorillas." },
                    ];
                }
                public partial class IndicatorViewDemoPage : ContentPage
                {
                    public IReadOnlyList<Animal> Animals { get; } = AnimalData.All;
                    public IndicatorViewDemoPage() { InitializeComponent(); BindingContext = this; }
                }
                """),

            "RefreshViewDemo" => (
                "RefreshViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:viewModels="clr-namespace:Test"
                             x:Class="Test.RefreshViewDemoPage"
                             Title="RefreshView"
                             x:DataType="viewModels:RefreshViewDemoPageViewModel">
                    <Grid>
                        <Label Text="Pull down to add items" />
                        <RefreshView IsRefreshing="{Binding IsRefreshing}"
                                     Command="{Binding RefreshCommand}">
                            <ScrollView>
                                <FlexLayout Direction="Row"
                                            Wrap="Wrap"
                                            BindableLayout.ItemsSource="{Binding Items}" />
                            </ScrollView>
                        </RefreshView>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                using Microsoft.Maui.Controls;
                public class RefreshViewDemoPageViewModel
                {
                    public bool IsRefreshing { get; set; }
                    public ObservableCollection<object> Items { get; } = new();
                    public ICommand RefreshCommand => new Command(() => { });
                }
                public partial class RefreshViewDemoPage : ContentPage
                {
                    public RefreshViewDemoPage()
                    {
                        InitializeComponent();
                        BindingContext = new RefreshViewDemoPageViewModel();
                    }
                }
                """),

            "SwipeViewDemo" => (
                "SwipeViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:viewModels="clr-namespace:Test"
                             x:Class="Test.SwipeViewDemoPage"
                             Title="SwipeView"
                             x:DataType="viewModels:SwipeViewDemoPageViewModel">
                    <CollectionView ItemsSource="{Binding Items}">
                        <CollectionView.ItemTemplate>
                            <DataTemplate>
                                <SwipeView>
                                    <SwipeView.RightItems>
                                        <SwipeItems>
                                            <SwipeItem Text="Delete"
                                                       BackgroundColor="#BE123C"
                                                       Command="{Binding Source={RelativeSource AncestorType={x:Type viewModels:SwipeViewDemoPageViewModel}}, Path=DeleteCommand}" />
                                        </SwipeItems>
                                    </SwipeView.RightItems>
                                    <Border>
                                        <Label Text="{Binding Name}" />
                                    </Border>
                                </SwipeView>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                using Microsoft.Maui.Controls;
                public class SwipeViewDemoPageViewModel
                {
                    public ObservableCollection<object> Items { get; } = new();
                    public ICommand DeleteCommand => new Command(() => { });
                }
                public partial class SwipeViewDemoPage : ContentPage
                {
                    public SwipeViewDemoPage()
                    {
                        InitializeComponent();
                        BindingContext = new SwipeViewDemoPageViewModel();
                    }
                }
                """),

            "EllipseDemo" => (
                "EllipseDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.EllipseDemoPage"
                             Title="Ellipse">
                    <VerticalStackLayout Spacing="24">
                        <Ellipse Fill="#7C5CFF"
                                 WidthRequest="150"
                                 HeightRequest="50"
                                 HorizontalOptions="Center" />
                        <Ellipse Stroke="#F43F5E"
                                 StrokeThickness="4"
                                 WidthRequest="150"
                                 HeightRequest="150"
                                 HorizontalOptions="Center" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class EllipseDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public EllipseDemoPage() { InitializeComponent(); }
                }
                """),

            "GraphicsViewDemo" => (
                "GraphicsViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.GraphicsViewDemoPage"
                             Title="GraphicsView">
                    <GraphicsView WidthRequest="300" HeightRequest="300"
                                  HorizontalOptions="Center"
                                  Drawable="{StaticResource drawable}" />
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class GraphicsViewDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public GraphicsViewDemoPage() { InitializeComponent(); }
                }
                """),

            "LineDemo" => (
                "LineDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.LineDemoPage"
                             Title="Line">
                    <Border MinimumHeightRequest="180" Padding="20">
                        <Line X1="40" Y1="0" X2="0" Y2="120"
                              Stroke="#F43F5E"
                              StrokeThickness="4"
                              StrokeLineCap="Round"
                              HorizontalOptions="Center"
                              VerticalOptions="Center" />
                    </Border>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class LineDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public LineDemoPage() { InitializeComponent(); }
                }
                """),

            "PolygonDemo" => (
                "PolygonDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.PolygonDemoPage"
                             Title="Polygon">
                    <Border MinimumHeightRequest="180" Padding="20">
                        <Polygon Points="0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200, 144 48"
                                 Fill="#7C5CFF"
                                 Stroke="#F59E0B"
                                 StrokeThickness="3"
                                 HorizontalOptions="Center"
                                 VerticalOptions="Center" />
                    </Border>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class PolygonDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public PolygonDemoPage() { InitializeComponent(); }
                }
                """),

            "PolylineDemo" => (
                "PolylineDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.PolylineDemoPage"
                             Title="Polyline">
                    <Border MinimumHeightRequest="180" Padding="20">
                        <Polyline Points="0,0 10,30 15,0 18,60 23,30 35,30 40,0 43,60 48,30 100,30"
                                  Stroke="#F43F5E"
                                  StrokeThickness="3"
                                  StrokeLineJoin="Round"
                                  Aspect="Uniform"
                                  WidthRequest="260"
                                  HeightRequest="160"
                                  HorizontalOptions="Center"
                                  VerticalOptions="Center" />
                    </Border>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class PolylineDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public PolylineDemoPage() { InitializeComponent(); }
                }
                """),

            "NavigationPageDemoPush" => (
                "NavigationPageDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.NavigationPageDemoPage"
                             Title="NavigationPage">
                    <VerticalStackLayout Spacing="12">
                        <Button Text="Go to Label demo page"
                                StyleId="LabelDemoPage"
                                Clicked="OnButtonClicked" />
                        <Button Text="Go to Image demo page"
                                StyleId="ImageDemoPage"
                                Clicked="OnButtonClicked" />
                        <Button Text="Go to BoxView demo page"
                                StyleId="BoxViewDemoPage"
                                Clicked="OnButtonClicked" />
                        <Button Text="Go to WebView demo page"
                                StyleId="WebViewDemoPage"
                                Clicked="OnButtonClicked" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class NavigationPageDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public NavigationPageDemoPage() { InitializeComponent(); }
                    void OnButtonClicked(object sender, System.EventArgs e) { }
                }
                """),

            "WebViewDemo" => (
                "WebViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.WebViewDemoPage"
                             Title="WebView">
                    <WebView Source="https://www.microsoft.com" />
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class WebViewDemoPage : Microsoft.Maui.Controls.ContentPage
                {
                    public WebViewDemoPage() { InitializeComponent(); }
                }
                """),

            "TabbedPageNamedColor" => (
                "TabbedPageDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <TabbedPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                            xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                            xmlns:models="clr-namespace:Test"
                            x:Class="Test.TabbedPageDemoPage"
                            Title="TabbedPage">
                    <TabbedPage.ItemsSource>
                        <x:Array Type="{x:Type models:NamedColor}">
                            <models:NamedColor Name="Red" Color="Red" />
                            <models:NamedColor Name="Green" Color="Green" />
                            <models:NamedColor Name="Blue" Color="Blue" />
                            <models:NamedColor Name="Yellow" Color="Yellow" />
                        </x:Array>
                    </TabbedPage.ItemsSource>
                    <TabbedPage.ItemTemplate>
                        <DataTemplate>
                            <ContentPage Title="{Binding Name}">
                                <Border Background="{Binding Color}"
                                        HeightRequest="160"
                                        WidthRequest="160" />
                            </ContentPage>
                        </DataTemplate>
                    </TabbedPage.ItemTemplate>
                </TabbedPage>
                """,
                """
                namespace Test;
                public partial class TabbedPageDemoPage : Microsoft.Maui.Controls.TabbedPage
                {
                    public TabbedPageDemoPage() { InitializeComponent(); }
                }
                public class NamedColor
                {
                    public string Name { get; set; } = "";
                    public Microsoft.Maui.Graphics.Color Color { get; set; } = Microsoft.Maui.Graphics.Colors.Red;
                }
                """),

            "FlyoutPageNamedColor" => (
                "FlyoutPageDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <FlyoutPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                            xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                            xmlns:models="clr-namespace:Test"
                            x:Class="Test.FlyoutPageDemoPage"
                            Title="FlyoutPage">
                    <FlyoutPage.Flyout>
                        <ContentPage Title="Color List">
                            <CollectionView SelectionMode="Single">
                                <CollectionView.ItemsSource>
                                    <x:Array Type="{x:Type models:NamedColor}">
                                        <models:NamedColor Name="Aqua" Color="Aqua" />
                                        <models:NamedColor Name="Lime" Color="Lime" />
                                    </x:Array>
                                </CollectionView.ItemsSource>
                            </CollectionView>
                        </ContentPage>
                    </FlyoutPage.Flyout>
                    <FlyoutPage.Detail>
                        <ContentPage Title="{Binding Name}">
                            <VerticalStackLayout>
                                <Border Background="{Binding Color}" HeightRequest="160" WidthRequest="160" />
                                <Label Text="{Binding Red, StringFormat='R = {0:F2}'}" />
                                <Label Text="{Binding Hue, StringFormat='Hue = {0:F2}'}" />
                                <Button Text="Choose a color" />
                            </VerticalStackLayout>
                        </ContentPage>
                    </FlyoutPage.Detail>
                </FlyoutPage>
                """,
                """
                namespace Test;
                public class NamedColor
                {
                    public string Name { get; set; } = "";
                    public string Color { get; set; } = "";
                    public float Red { get; set; }
                    public float Hue { get; set; }
                }
                public partial class FlyoutPageDemoPage : Microsoft.Maui.Controls.FlyoutPage
                {
                    public FlyoutPageDemoPage() { InitializeComponent(); }
                }
                """),

            "SizedCardZeroPadding" => (
                "AvatarPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.AvatarPage">
                    <Border WidthRequest="44" HeightRequest="44" StrokeThickness="0">
                        <Label Text="JD" HorizontalTextAlignment="Center" VerticalTextAlignment="Center" />
                    </Border>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AvatarPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "DecimalKeypadCommands" => (
                "DecimalKeypadPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.DecimalKeypadPage"
                             x:DataType="local:DecimalKeypadViewModel">
                    <VerticalStackLayout>
                        <Label Text="{Binding Entry}" />
                        <Button Text="CLEAR" Command="{Binding ClearCommand}" />
                        <Button Text="{x:Static local:MaterialIcons.Backspace}"
                                FontFamily="MaterialIcons"
                                Command="{Binding BackspaceCommand}" />
                        <Button Text="7" Command="{Binding DigitCommand}" CommandParameter="7" />
                        <Button Text="." Command="{Binding DigitCommand}" CommandParameter="." />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Windows.Input;
                public static class MaterialIcons { public const string Backspace = "\ue14a"; }
                public class DecimalKeypadViewModel : System.ComponentModel.INotifyPropertyChanged
                {
                    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
                    string entry = "0";
                    public DecimalKeypadViewModel()
                    {
                        ClearCommand = new Command(execute: () => { Entry = "0"; RefreshCanExecutes(); });
                        BackspaceCommand = new Command(
                            execute: () =>
                            {
                                Entry = Entry.Substring(0, Entry.Length - 1);
                                if (Entry == "") Entry = "0";
                                RefreshCanExecutes();
                            },
                            canExecute: () => Entry.Length > 1 || Entry != "0");
                        DigitCommand = new Command<string>(
                            execute: (string arg) =>
                            {
                                Entry += arg;
                                if (Entry.StartsWith("0") && !Entry.StartsWith("0."))
                                    Entry = Entry.Substring(1);
                                RefreshCanExecutes();
                            },
                            canExecute: (string arg) => !(arg == "." && Entry.Contains(".")));
                    }
                    void RefreshCanExecutes() { }
                    public string Entry
                    {
                        get => entry;
                        private set
                        {
                            if (entry != value)
                            {
                                entry = value;
                                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs("Entry"));
                            }
                        }
                    }
                    public ICommand ClearCommand { get; private set; }
                    public ICommand BackspaceCommand { get; private set; }
                    public ICommand DigitCommand { get; private set; }
                }
                """),

            "PersonEntryCommands" => (
                "PersonEntryPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.PersonEntryPage"
                             x:DataType="local:PersonCollectionViewModel">
                    <VerticalStackLayout>
                        <Button Text="New" Command="{Binding NewCommand}" />
                        <Grid IsEnabled="{Binding IsEditing}">
                            <Grid BindingContext="{Binding PersonEdit}">
                                <Entry Text="{Binding Name}" />
                                <Stepper Value="{Binding Age}" Maximum="100" />
                                <Entry Text="{Binding Skills}" />
                            </Grid>
                        </Grid>
                        <Button Text="Submit" Command="{Binding SubmitCommand}" />
                        <Button Text="Cancel" Command="{Binding CancelCommand}" />
                        <VerticalStackLayout BindableLayout.ItemsSource="{Binding Persons}">
                            <BindableLayout.EmptyView>
                                <Label Text="People you submit appear here." />
                            </BindableLayout.EmptyView>
                            <BindableLayout.ItemTemplate>
                                <DataTemplate>
                                    <Label>
                                        <Label.FormattedText>
                                            <FormattedString>
                                                <Span Text="{Binding Name}" />
                                                <Span Text="{Binding Age, StringFormat=', age {0}'}" />
                                            </FormattedString>
                                        </Label.FormattedText>
                                    </Label>
                                </DataTemplate>
                            </BindableLayout.ItemTemplate>
                        </VerticalStackLayout>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                public class PersonViewModel
                {
                    public string Name { get; set; }
                    public double Age { get; set; }
                    public string Skills { get; set; }
                }
                public class PersonCollectionViewModel
                {
                    PersonViewModel personEdit;
                    bool isEditing;
                    public PersonCollectionViewModel()
                    {
                        NewCommand = new Command(
                            execute: () =>
                            {
                                PersonEdit = new PersonViewModel();
                                PersonEdit.PropertyChanged += OnPersonEditPropertyChanged;
                                IsEditing = true;
                                RefreshCanExecutes();
                            },
                            canExecute: () => !IsEditing);
                        SubmitCommand = new Command(
                            execute: () =>
                            {
                                PersonEdit.PropertyChanged -= OnPersonEditPropertyChanged;
                                Persons.Add(PersonEdit);
                                PersonEdit = null;
                                IsEditing = false;
                                RefreshCanExecutes();
                            },
                            canExecute: () => PersonEdit != null && PersonEdit.Name != null && PersonEdit.Name.Length > 1 && PersonEdit.Age > 0);
                        CancelCommand = new Command(
                            execute: () =>
                            {
                                PersonEdit.PropertyChanged -= OnPersonEditPropertyChanged;
                                PersonEdit = null;
                                IsEditing = false;
                                RefreshCanExecutes();
                            },
                            canExecute: () => IsEditing);
                    }
                    void OnPersonEditPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs args) { }
                    void RefreshCanExecutes() { }
                    public bool IsEditing { get => isEditing; private set => isEditing = value; }
                    public PersonViewModel PersonEdit { get => personEdit; set => personEdit = value; }
                    public ICommand NewCommand { get; private set; }
                    public ICommand SubmitCommand { get; private set; }
                    public ICommand CancelCommand { get; private set; }
                    public ObservableCollection<PersonViewModel> Persons { get; } = new();
                }
                """),

            "DeleteEmployeeCommand" => (
                "FindAncestorPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.FindAncestorPage"
                             x:DataType="local:PeopleViewModel">
                    <CollectionView ItemsSource="{Binding Employees}">
                        <CollectionView.ItemTemplate>
                            <DataTemplate>
                                <Grid>
                                    <Label Text="{Binding Fullname}" />
                                    <Button Text="Delete"
                                            Command="{Binding DeleteEmployeeCommand}"
                                            CommandParameter="{Binding}" />
                                </Grid>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.ObjectModel;
                using System.Windows.Input;
                public class Person
                {
                    public string Forename { get; set; }
                    public string Surname { get; set; }
                    public string Fullname => Forename + " " + Surname;
                }
                public class PeopleViewModel
                {
                    public ObservableCollection<Person> Employees { get; set; }
                    public ICommand DeleteEmployeeCommand { get; private set; }
                    public PeopleViewModel()
                    {
                        Employees = new ObservableCollection<Person>
                        {
                            new Person { Forename = "John", Surname = "Doe" }
                        };
                    DeleteEmployeeCommand = new Command((employee) =>
                        {
                            Employees.Remove(employee as Person);
                        });
                    }
                }
                public partial class FindAncestorPage
                {
                    public PeopleViewModel DefaultViewModel { get; } = new PeopleViewModel();
                }
                """),

            "CardViewExpander" => (
                "MultiBindingPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.MultiBindingPage">
                    <ContentPage.Resources>
                        <FontImageSource x:Key="PersonIcon" Glyph="{x:Static local:MaterialIcons.Person}" FontFamily="MaterialIcons" Color="White" />
                        <ControlTemplate x:Key="CardViewExpanderControlTemplate">
                            <local:Expander IsExpanded="{Binding IsExpanded}" RowDefinitions="Auto,Auto">
                                <local:Expander.GestureRecognizers>
                                    <TapGestureRecognizer Tapped="OnTapGestureRecognized" />
                                </local:Expander.GestureRecognizers>
                                <Label Text="{Binding CardTitle}" />
                                <Label Text="{x:Static local:MaterialIcons.ExpandMore}" FontFamily="MaterialIcons" />
                                <Image Source="{Binding IconImageSource}" WidthRequest="28" HeightRequest="28" />
                                <Label Text="{Binding CardDescription}" />
                            </local:Expander>
                        </ControlTemplate>
                    </ContentPage.Resources>
                    <controls:CardViewExpander CardTitle="John Doe"
                                               CardDescription="Lorem"
                                               IconImageSource="{StaticResource PersonIcon}"
                                               ControlTemplate="{StaticResource CardViewExpanderControlTemplate}"
                                               IsExpanded="True" />
                </ContentPage>
                """,
                """
                namespace Test;
                public static class MaterialIcons { public const string Person = "\ue7fd"; public const string ExpandMore = "\ue5cf"; }
                public class Expander : Microsoft.Maui.Controls.Grid
                {
                    public bool IsExpanded { get; set; }
                }
                namespace Test.Controls;
                public class CardViewExpander : Microsoft.Maui.Controls.ContentView
                {
                    public string CardTitle { get; set; }
                    public string CardDescription { get; set; }
                    public object IconImageSource { get; set; }
                    public bool IsExpanded { get; set; }
                }
                public class MultiBindingViewModel
                {
                    public string Status { get; set; }
                }
                """),

            "SeparatorHairline" => (
                "SelfPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.SelfPage">
                    <VerticalStackLayout>
                        <controls:Separator />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class SelfPage { }\n"),

            "BoxViewSelfHeight" => (
                "SquarePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.SquarePage">
                    <BoxView Color="#F43F5E"
                             WidthRequest="200"
                             HeightRequest="{Binding Source={RelativeSource Self}, Path=WidthRequest}" />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class SquarePage { }\n"),

            "BoxViewFilledRectangle" => (
                "BoxViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BoxViewDemoPage"
                             Title="BoxView">
                    <BoxView Color="{StaticResource Sky}"
                             CornerRadius="24"
                             WidthRequest="150"
                             HeightRequest="150"
                             HorizontalOptions="Center"
                             VerticalOptions="Center" />
                </ContentPage>
                """,
                """
                namespace Test;
                using Microsoft.Maui.Controls;
                public partial class BoxViewDemoPage : ContentPage
                {
                    public BoxViewDemoPage() { InitializeComponent(); }
                }
                """),

            "BorderAsymmetricCorner" => (
                "BorderPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BorderPage">
                    <Border Stroke="#F59E0B"
                            StrokeThickness="4"
                            Background="#7C5CFF"
                            Padding="20,10"
                            HorizontalOptions="Center"
                            VerticalOptions="Center">
                        <Border.StrokeShape>
                            <RoundRectangle CornerRadius="40,0,0,40" />
                        </Border.StrokeShape>
                        <Label Text=".NET MAUI"
                               TextColor="White"
                               FontSize="18" />
                    </Border>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class BorderPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "AbsoluteLayout" => (
                "AbsoluteLayoutDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.AbsoluteLayoutDemoPage"
                             Title="AbsoluteLayout">
                    <AbsoluteLayout>
                        <Label Text="AbsoluteLayout"
                               AbsoluteLayout.LayoutFlags="PositionProportional"
                               AbsoluteLayout.LayoutBounds="0.25,0.25,AutoSize,AutoSize" />
                        <Label Text="AbsoluteLayout"
                               TextColor="#512BD4"
                               AbsoluteLayout.LayoutFlags="PositionProportional"
                               AbsoluteLayout.LayoutBounds="0.75,0.25,AutoSize,AutoSize" />
                    </AbsoluteLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class AbsoluteLayoutDemoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "PageScopedImplicitButton" => (
                "EnableButtonsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.EnableButtonsPage"
                             Title="Enable buttons">
                    <VerticalStackLayout>
                        <Button Text="Search" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class EnableButtonsPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "BorderZeroPadding" => (
                "FlagBorderPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.FlagBorderPage">
                    <Border StrokeShape="RoundRectangle 8"
                            HorizontalOptions="Center">
                        <Image Source="flag.png" WidthRequest="100" />
                    </Border>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class FlagBorderPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "LocalizedResxStrings" => (
                "LocalizedPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             xmlns:strings="clr-namespace:Test.Resources.Strings"
                             x:Class="Test.LocalizedPage"
                             Title="{x:Static strings:AppResources.NotesTitle}">
                    <ScrollView>
                        <VerticalStackLayout>
                            <Label x:Name="CultureLabel" TextTransform="Uppercase" />
                            <Label Text="{x:Static local:MaterialIcons.Language}" FontFamily="MaterialIcons" />
                            <Label Text="{x:Static strings:AppResources.NotesTitle}" />
                            <Image Source="flag.png" WidthRequest="100" />
                            <Entry Placeholder="{x:Static strings:AppResources.NotesPlaceholder}" />
                            <Button Text="{x:Static strings:AppResources.AddButton}" />
                            <Button Text="{x:Static strings:AppResources.SettingsTitle}"
                                    Clicked="OnSettingsClicked">
                                <Button.ImageSource>
                                    <FontImageSource FontFamily="MaterialIcons"
                                                     Glyph="{x:Static local:MaterialIcons.FormatTextdirectionRToL}"
                                                     Size="20" />
                                </Button.ImageSource>
                            </Button>
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                using System.Globalization;
                namespace Test;
                public partial class LocalizedPage : Microsoft.Maui.Controls.ContentPage
                {
                    public LocalizedPage() { InitializeComponent(); CultureLabel.Text = CultureInfo.CurrentUICulture.NativeName; }
                    async void OnSettingsClicked(object sender, EventArgs e)
                    {
                        await Navigation.PushAsync(new SettingsPage());
                    }
                }
                """),

            "ButtonPressedChrome" => (
                "PressedChromePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.PressedChromePage"
                             Title="Pressed chrome">
                    <VerticalStackLayout>
                        <Button Text="Add Note" />
                        <Button Text="Settings" Style="{StaticResource TonalButton}" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class PressedChromePage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ButtonDisabledChrome" => (
                "EnableButtonsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.EnableButtonsPage"
                             Title="Enable buttons">
                    <ContentPage.Resources>
                        <local:IntToBoolConverter x:Key="intToBool" />
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Entry x:Name="entry1" Text="" />
                        <Button Text="Search"
                                IsEnabled="{Binding Source={x:Reference entry1}, Path=Text.Length, Converter={StaticResource intToBool}}" />
                        <Button Text="Locked" IsEnabled="False" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic class IntToBoolConverter { }\n"),

            "StaticCollectionXStatic" or "ApplicationItemTemplate" => (
                "CatsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:data="clr-namespace:Test"
                             x:Class="Test.CatsPage"
                             Title="Cats">
                    <CollectionView ItemsSource="{x:Static data:CatData.Cats}"
                                    ItemTemplate="{StaticResource AnimalTemplate}" />
                </ContentPage>
                """,
                """
                namespace Test;
                public class Animal
                {
                    public string Name { get; set; }
                    public string Location { get; set; }
                    public string ImageUrl { get; set; }
                }
                public static class CatData
                {
                    public static System.Collections.Generic.IList<Animal> Cats { get; private set; }
                    static CatData()
                    {
                        Cats = new System.Collections.Generic.List<Animal>();
                        Cats.Add(new Animal { Name = "Abyssinian", Location = "Ethiopia", ImageUrl = "cat.png" });
                    }
                }
                public partial class CatsPage : Microsoft.Maui.Controls.ContentPage { }
                """),

            "ContentViewRoot" => (
                "CatDetailPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test"
                             x:Class="Test.CatDetailPage"
                             Title="Cat Details">
                    <controls:AnimalDetailView />
                </ContentPage>
                """,
                "namespace Test;\npublic partial class CatDetailPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "ShellChromeHub" => (
                "CatsPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:data="clr-namespace:Test"
                             xmlns:controls="clr-namespace:Test"
                             x:Class="Test.CatsPage"
                             Title="Cats">
                    <Shell.SearchHandler>
                        <controls:AnimalSearchHandler Placeholder="Search cats" ShowsResults="true" />
                    </Shell.SearchHandler>
                    <CollectionView ItemsSource="{x:Static data:CatData.Cats}"
                                    ItemTemplate="{StaticResource AnimalTemplate}"
                                    SelectionMode="Single"
                                    SelectionChanged="OnCollectionViewSelectionChanged" />
                </ContentPage>
                """,
                """
                namespace Test;
                public class Animal
                {
                    public string Name { get; set; }
                    public string Location { get; set; }
                    public string ImageUrl { get; set; }
                }
                public static class CatData
                {
                    public static System.Collections.Generic.IList<Animal> Cats { get; private set; }
                    static CatData()
                    {
                        Cats = new System.Collections.Generic.List<Animal>();
                        Cats.Add(new Animal { Name = "Abyssinian", Location = "Ethiopia", ImageUrl = "cat.png" });
                    }
                }
                public partial class CatsPage : Microsoft.Maui.Controls.ContentPage { }
                """),

            "DockPanelSpacingZero" => (
                "DockPanelSpacingZeroPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.DockPanelSpacingZeroPage"
                             Title="Dock">
                    <DockLayout Spacing="0">
                        <Label DockLayout.Dock="Top" Text="Chrome" />
                        <Label Text="Page" />
                    </DockLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class DockPanelSpacingZeroPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "BlazorWebView" => (
                "BlazorWebViewDemoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.BlazorWebViewDemoPage"
                             Title="BlazorWebView">
                    <Border Padding="0">
                        <BlazorWebView HostPage="wwwroot/index.html">
                            <BlazorWebView.RootComponents>
                                <RootComponent Selector="#app" ComponentType="{x:Type local:Main}" />
                            </BlazorWebView.RootComponents>
                        </BlazorWebView>
                    </Border>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class BlazorWebViewDemoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            // Catalog helper files are asserted via Shared after migrate copies them.
            "ModalPageChrome" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MainPage">
                    <CollectionView SelectionChanged="OnSelectionChanged">
                        <CollectionView.ItemTemplate>
                            <DataTemplate>
                                <Label Text="{Binding Name}" />
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MainPage : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnSelectionChanged(object? sender, Microsoft.Maui.Controls.SelectionChangedEventArgs e)
                    {
                        await Navigation.PushModalAsync(new DetailPage());
                    }
                    void Seed()
                    {
                        _ = new Contact { Name = "Jane Doe", Age = 30 };
                    }
                }
                """),

            "PushModalPage" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MainPage">
                    <CollectionView SelectionChanged="OnSelectionChanged">
                        <CollectionView.ItemTemplate>
                            <DataTemplate>
                                <Label Text="{Binding Name}" />
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MainPage : Microsoft.Maui.Controls.ContentPage
                {
                    public MainPage()
                    {
                        InitializeComponent();
                    }

                    async void OnSelectionChanged(object? sender, Microsoft.Maui.Controls.SelectionChangedEventArgs e)
                    {
                        await Navigation.PushModalAsync(new DetailPage());
                    }
                }
                """),

            "InsertPageBeforeNavStack" => (
                "LoginPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.LoginPage"
                             Title="Login">
                    <ScrollView>
                        <VerticalStackLayout>
                            <Entry x:Name="usernameEntry" Placeholder="username" />
                            <Entry x:Name="passwordEntry" IsPassword="true" Placeholder="password" />
                            <Button Text="Login" Clicked="OnLoginButtonClicked" />
                            <Label x:Name="messageLabel" />
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class LoginPage : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnLoginButtonClicked(object? sender, EventArgs e)
                    {
                        Navigation.InsertPageBefore(new MainPage(), this);
                        await Navigation.PopAsync();
                    }
                }
                """),

            "PushPopNavStack" => (
                "MainPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MainPage"
                             Title="Main Page">
                    <ScrollView>
                        <VerticalStackLayout>
                            <Label x:Name="dateLabel" Text="Date" />
                            <Button Text="Next Page" Clicked="OnNavigateButtonClicked" />
                        </VerticalStackLayout>
                    </ScrollView>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class MainPage : Microsoft.Maui.Controls.ContentPage
                {
                    public MainPage(string date)
                    {
                        InitializeComponent();
                        dateLabel.Text = date;
                    }

                    async void OnNavigateButtonClicked(object? sender, EventArgs e)
                    {
                        var contact = new Contact
                        {
                            Name = "Jane Doe",
                            Age = 30,
                            Occupation = "Developer",
                            Country = "USA"
                        };
                        var secondPage = new SecondPage();
                        secondPage.BindingContext = contact;
                        await Navigation.PushAsync(secondPage);
                    }
                }
                """),

            "TriggersParity" => (
                "PropertyTriggerPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.PropertyTriggerPage"
                             Title="Property trigger">
                    <ContentPage.Resources>
                        <Style TargetType="Entry">
                            <Style.Triggers>
                                <Trigger TargetType="Entry" Property="IsFocused" Value="True">
                                    <Setter Property="BackgroundColor" Value="#F59E0B" />
                                    <Setter Property="TextColor" Value="#17151F" />
                                    <Setter Property="PlaceholderColor" Value="#3F3B4D" />
                                </Trigger>
                            </Style.Triggers>
                        </Style>
                    </ContentPage.Resources>
                    <VerticalStackLayout>
                        <Entry Placeholder="Enter name">
                            <Entry.Triggers>
                                <Trigger TargetType="Entry" Property="IsFocused" Value="True">
                                    <Setter Property="BackgroundColor" Value="#F59E0B" />
                                </Trigger>
                            </Entry.Triggers>
                        </Entry>
                        <Entry Placeholder="Enter address" />
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class PropertyTriggerPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "VideoPlayback" => (
                "VideoPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.VideoPage"
                             Title="Video">
                    <VerticalStackLayout>
                        <controls:Video AutoPlay="False"
                                        AreTransportControlsEnabled="False"
                                        Source="{StaticResource BigBuckBunny}" />
                        <controls:Video IsLooping="true">
                            <controls:Video.Source>
                                <controls:ResourceVideoSource>
                                    <controls:ResourceVideoSource.Path>
                                        <OnPlatform x:TypeArguments="x:String">
                                            <On Platform="Android" Value="AndroidVideo.mp4" />
                                            <On Platform="iOS" Value="AppleVideo.mp4" />
                                        </OnPlatform>
                                    </controls:ResourceVideoSource.Path>
                                </controls:ResourceVideoSource>
                            </controls:Video.Source>
                        </controls:Video>
                        <CollectionView SelectionMode="Single">
                            <CollectionView.ItemsSource>
                                <x:Array Type="{x:Type controls:VideoInfo}">
                                    <controls:VideoInfo DisplayName="Sintel" VideoSource="{StaticResource Sintel}" />
                                </x:Array>
                            </CollectionView.ItemsSource>
                            <CollectionView.ItemTemplate>
                                <DataTemplate x:DataType="controls:VideoInfo">
                                    <Label Text="{Binding DisplayName}" />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                        </CollectionView>
                    </VerticalStackLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic partial class VideoPage : Microsoft.Maui.Controls.ContentPage { }\n"),

            "VideoTransport" => (
                "TransportPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.TransportPage"
                             Title="Transport">
                    <Grid RowDefinitions="*,Auto,Auto">
                        <controls:Video x:Name="video"
                                        AutoPlay="False"
                                        AreTransportControlsEnabled="False"
                                        Source="{StaticResource BigBuckBunny}" />
                        <ActivityIndicator Color="White" IsVisible="False">
                            <ActivityIndicator.Triggers>
                                <DataTrigger TargetType="ActivityIndicator"
                                             Binding="{Binding Source={x:Reference video}, Path=Status}"
                                             Value="{x:Static controls:VideoStatus.NotReady}">
                                    <Setter Property="IsVisible" Value="True" />
                                    <Setter Property="IsRunning" Value="True" />
                                </DataTrigger>
                            </ActivityIndicator.Triggers>
                        </ActivityIndicator>
                        <Grid Grid.Row="1" ColumnDefinitions="*,*,*" BindingContext="{x:Reference video}">
                            <Label Text="{Binding Path=Position, StringFormat='{0:hh\\:mm\\:ss}'}" />
                            <Button Grid.Column="1" Text="Play" Clicked="OnPlayPauseButtonClicked">
                                <Button.Triggers>
                                    <DataTrigger TargetType="Button" Binding="{Binding Status}"
                                                 Value="{x:Static controls:VideoStatus.Playing}">
                                        <Setter Property="Text" Value="Pause" />
                                    </DataTrigger>
                                    <DataTrigger TargetType="Button" Binding="{Binding Status}"
                                                 Value="{x:Static controls:VideoStatus.NotReady}">
                                        <Setter Property="IsEnabled" Value="False" />
                                    </DataTrigger>
                                </Button.Triggers>
                            </Button>
                            <Button Grid.Column="2" Text="Stop" Clicked="OnStopButtonClicked" />
                        </Grid>
                        <controls:PositionSlider Grid.Row="2"
                                                 BindingContext="{x:Reference video}"
                                                 Duration="{Binding Duration}"
                                                 Position="{Binding Position}" />
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class TransportPage : Microsoft.Maui.Controls.ContentPage
                {
                    void OnPlayPauseButtonClicked(object sender, System.EventArgs args)
                    {
                        if (video.Status == VideoStatus.Playing) video.Pause();
                        else if (video.Status == VideoStatus.Paused) video.Play();
                    }

                    void OnStopButtonClicked(object sender, System.EventArgs args)
                    {
                        video.Stop();
                    }
                }
                """),

            "MediaPickVideo" => (
                "LibraryPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.LibraryPage"
                             Title="Library">
                    <Grid RowDefinitions="*,Auto">
                        <controls:Video x:Name="video" />
                        <Grid IsVisible="False" InputTransparent="True">
                            <Grid.Triggers>
                                <DataTrigger TargetType="Grid"
                                             Binding="{Binding Source={x:Reference video}, Path=Source}"
                                             Value="{x:Null}">
                                    <Setter Property="IsVisible" Value="True" />
                                </DataTrigger>
                            </Grid.Triggers>
                            <Label Text="Pick a video from your library" />
                        </Grid>
                        <Button Grid.Row="1" Text="Show Video Library" Clicked="OnShowVideoLibraryClicked" />
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class LibraryPage : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnShowVideoLibraryClicked(object sender, System.EventArgs e)
                    {
                        var pickedVideos = await MediaPicker.PickVideosAsync(new MediaPickerOptions { SelectionLimit = 1 });
                        var pickedVideo = pickedVideos.FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(pickedVideo?.FileName))
                            video.Source = new FileVideoSource { File = pickedVideo.FullPath };
                    }
                }
                """),

            "VideoSourceSelection" => (
                "SelectPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:controls="clr-namespace:Test.Controls"
                             x:Class="Test.SelectPage"
                             Title="Select">
                    <Grid RowDefinitions="*,Auto">
                        <controls:Video x:Name="video" />
                        <CollectionView Grid.Row="1"
                                        SelectionMode="Single"
                                        SelectionChanged="OnCollectionViewSelectionChanged">
                            <CollectionView.ItemsSource>
                                <x:Array Type="{x:Type x:String}">
                                    <x:String>Big Buck Bunny</x:String>
                                    <x:String>Sintel</x:String>
                                </x:Array>
                            </CollectionView.ItemsSource>
                            <CollectionView.ItemTemplate>
                                <DataTemplate x:DataType="x:String">
                                    <Label Text="{Binding .}" />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                        </CollectionView>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public partial class SelectPage : Microsoft.Maui.Controls.ContentPage
                {
                    void OnCollectionViewSelectionChanged(object sender, SelectionChangedEventArgs e)
                    {
                        string key = ((string)e.CurrentSelection.FirstOrDefault()).Replace(" ", "").Replace("'", "");
                        video.Source = (UriVideoSource)Application.Current.Resources[key];
                    }
                }
                """),

            "ListViewTwoWaySelectedItem" => (
                "BookingView",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BookingView">
                    <Grid>
                        <ListView ItemsSource="{Binding Suggestions}"
                                  SelectedItem="{Binding Suggestion, Mode=TwoWay}">
                            <ListView.ItemTemplate>
                                <DataTemplate>
                                    <ViewCell>
                                        <Label Text="{Binding}" />
                                    </ViewCell>
                                </DataTemplate>
                            </ListView.ItemTemplate>
                        </ListView>
                        <Grid>
                            <Grid.GestureRecognizers>
                                <TapGestureRecognizer Command="{Binding NextCommand}" />
                            </Grid.GestureRecognizers>
                            <Label Text="NEXT" />
                        </Grid>
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading.Tasks;
                using System.Windows.Input;
                public class BookingViewModel {
                    public IEnumerable<string> Suggestions { get; set; } = new[] { "Seattle, United States", "Seville, Spain" };
                    public string Suggestion { get; set; }
                    public bool IsNextEnabled { get; set; }
                    public ICommand NextCommand => new AsyncCommand(NextAsync);
                    async Task NextAsync() {
                        var city = Suggestions.FirstOrDefault(c => c.ToString().Equals(Suggestion));
                        if (city != null) {
                            await NavigationService.NavigateToAsync<BookingCalendarViewModel>(city);
                        }
                    }
                    public Task PushDetail() => Application.Current.MainPage.Navigation.PushModalAsync(new DetailPage());
                    public Task PushCalendar() => Application.Current.MainPage.Navigation.PushAsync(new BookingCalendarView());
                }
                public class BookingCalendarViewModel { }
                public static class NavigationService {
                    public static Task NavigateToAsync<T>(object arg) => Task.CompletedTask;
                }
                """),

            "ListViewItemTappedCommand" => (
                "BookingHotelsView",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:behaviors="clr-namespace:Test"
                             x:Class="Test.BookingHotelsView">
                    <ListView ItemsSource="{Binding Hotels}"
                              behaviors:ItemTappedCommandListView.ItemTappedCommand="{Binding HotelSelectedCommand}">
                        <ListView.ItemTemplate>
                            <DataTemplate>
                                <ViewCell>
                                    <Label Text="{Binding Name}" />
                                </ViewCell>
                            </DataTemplate>
                        </ListView.ItemTemplate>
                    </ListView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                using System.Threading.Tasks;
                using System.Windows.Input;
                public class Hotel {
                    public string Name { get; set; }
                }
                public class BookingHotelsViewModel {
                    public IEnumerable<Hotel> Hotels { get; set; } = new[] { new Hotel { Name = "Secret Camp Hotel" } };
                    public ICommand HotelSelectedCommand => new Command<Hotel>(OnSelectHotelAsync);
                    async void OnSelectHotelAsync(Hotel item) {
                        if (item != null) {
                            var navigationParameter = new Dictionary<string, object> {
                                { "hotel", item }
                            };
                            await NavigationService.NavigateToAsync<BookingHotelViewModel>(navigationParameter);
                        }
                    }
                    public Task PushDetail() => Application.Current.MainPage.Navigation.PushModalAsync(new DetailPage());
                    public Task PushHotel() => Application.Current.MainPage.Navigation.PushAsync(new BookingHotelView());
                }
                public class BookingHotelViewModel { }
                public static class NavigationService {
                    public static Task NavigateToAsync<T>(object arg) => Task.CompletedTask;
                }
                """),

            "GridOnPlatformRowHeight" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Grid>
                        <Grid.RowDefinitions>
                            <RowDefinition>
                                <RowDefinition.Height>
                                    <OnPlatform x:TypeArguments="GridLength">
                                        <On Platform="iOS" Value="370" />
                                        <On Platform="Android, UWP" Value="400" />
                                    </OnPlatform>
                                </RowDefinition.Height>
                            </RowDefinition>
                            <RowDefinition Height="60" />
                            <RowDefinition Height="*" />
                        </Grid.RowDefinitions>
                        <Label Grid.Row="1" Text="The Hotel" />
                    </Grid>
                </ContentPage>
                """,
                """
                namespace Test;
                public class HotelPageViewModel { }
                """),

            "ConstructorSetsBoolDefault" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Label Text="{Binding MyHotel}" />
                </ContentPage>
                """,
                """
                namespace Test;
                public class HotelPageViewModel {
                    public HotelPageViewModel() { SetMyHotel(); }
                    public bool MyHotel { get; set; }
                    public bool Rooms { get; set; }
                    void SetMyHotel() {
                        MyHotel = true;
                        Rooms = false;
                    }
                }
                """),

            "EmptyGridTabUnderline" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Grid>
                        <Label Text="The hotel" />
                        <Grid BackgroundColor="#F4F5F5" HeightRequest="1" VerticalOptions="End" />
                        <Grid BackgroundColor="#378D93" HeightRequest="2" VerticalOptions="End" Margin="24,1" />
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic class HotelPageViewModel { }\n"),

            "ServiceNameToIconConverter" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Image Source="{Binding Name, Converter={StaticResource ServiceNameToIconConverter}}"
                           HeightRequest="60" />
                </ContentPage>
                """,
                """
                namespace Test;
                public class HotelPageViewModel {
                    public string Name { get; set; } = "Air conditioning";
                }
                """),

            "CheckInTimeConverter" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Label Text="{Binding CheckInTime, Converter={StaticResource CheckInTimeConverter}}" />
                </ContentPage>
                """,
                """
                namespace Test;
                public class HotelPageViewModel {
                    public string CheckInTime { get; set; } = "12:00:00";
                }
                """),

            "ShowConfirmBooking" => (
                "HotelPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HotelPage">
                    <Grid>
                        <Label Text="BOOK NOW">
                            <Label.GestureRecognizers>
                                <TapGestureRecognizer Command="{Binding BookingCommand}" />
                            </Label.GestureRecognizers>
                        </Label>
                    </Grid>
                </ContentPage>
                """,
                """
                using System.Threading.Tasks;
                using System.Windows.Input;
                namespace Test;
                public class HotelPageViewModel {
                    public string HotelName { get; set; } = "Secret Camp Hotel";
                    public bool HasBooking { get; set; }
                    public ICommand BookingCommand => new AsyncCommand(BookingAsync);
                    async Task BookingAsync() {
                        var booking = await DialogService.ShowConfirmAsync(
                            "Do you want to book a room in " + HotelName + "?",
                            "Booking",
                            "Yes",
                            "No");
                        if (booking) {
                            HasBooking = true;
                            await NavigationService.NavigateToAsync<MainViewModel>();
                        }
                    }
                }
                public class AsyncCommand : ICommand {
                    public AsyncCommand(Func<Task> execute) { }
                    public event EventHandler CanExecuteChanged;
                    public bool CanExecute(object parameter) => true;
                    public void Execute(object parameter) { }
                }
                public static class DialogService {
                    public static Task<bool> ShowConfirmAsync(string message, string title, string ok, string cancel) => Task.FromResult(true);
                }
                public static class NavigationService {
                    public static Task NavigateToAsync<T>() => Task.CompletedTask;
                    public static Task PopAsync() => Task.CompletedTask;
                }
                public class MainViewModel { }
                """),

            "ImageAspectFit" => (
                "ImageAspectFitPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.ImageAspectFitPage">
                    <Grid>
                        <Image Source="be_green.png" Aspect="AspectFit" />
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic class ImageAspectFitPageViewModel { }\n"),

            "SKCanvasView" => (
                "SKCanvasViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:skia="clr-namespace:SkiaSharp.Views.Forms;assembly=SkiaSharp.Views.Forms"
                             x:Class="Test.SKCanvasViewPage">
                    <AbsoluteLayout>
                        <skia:SKCanvasView AbsoluteLayout.LayoutFlags="All" AbsoluteLayout.LayoutBounds="0,0,1,1" />
                    </AbsoluteLayout>
                </ContentPage>
                """,
                "namespace Test;\npublic class SKCanvasViewPageViewModel { }\n"),

            "HorizontalListView" => (
                "HorizontalListViewPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:sharpnado="clr-namespace:Sharpnado.Presentation.Forms.RenderedViews;assembly=Sharpnado.Presentation.Forms"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.HorizontalListViewPage"
                             x:DataType="local:HorizontalListViewPageViewModel">
                    <sharpnado:HorizontalListView HeightRequest="96" ItemsSource="{Binding GalleryPhotos}">
                        <sharpnado:HorizontalListView.ItemTemplate>
                            <DataTemplate>
                                <Image Source="{Binding ImageUrl}" WidthRequest="80" HeightRequest="80" />
                            </DataTemplate>
                        </sharpnado:HorizontalListView.ItemTemplate>
                    </sharpnado:HorizontalListView>
                </ContentPage>
                """,
                """
                namespace Test;
                using System.Collections.Generic;
                public class HorizontalListViewPageViewModel {
                    public List<GalleryPhoto> GalleryPhotos { get; set; } = new();
                }
                public class GalleryPhoto { public string ImageUrl { get; set; } = "capture.png"; }
                """),

            "BorderlessEntryEffect" => (
                "BorderlessEntryEffectPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:effects="clr-namespace:Test"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.BorderlessEntryEffectPage"
                             x:DataType="local:BorderlessEntryEffectPageViewModel">
                    <Entry Text="{Binding Email}">
                        <Entry.Effects>
                            <effects:BorderlessEntryEffect />
                        </Entry.Effects>
                    </Entry>
                </ContentPage>
                """,
                "namespace Test;\npublic class BorderlessEntryEffectPageViewModel { public string Email { get; set; } = \"\"; }\npublic class BorderlessEntryEffect : Xamarin.Forms.RoutingEffect { public BorderlessEntryEffect() : base(\"Test.BorderlessEntryEffect\") { } }\n"),

            "MultilineButtonEffect" => (
                "MultilineButtonEffectPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:effects="clr-namespace:Test"
                             x:Class="Test.MultilineButtonEffectPage">
                    <Button Text="Start Smart Shopping&#x0a;by taking a photo">
                        <Button.Effects>
                            <effects:MultilineButtonEffect />
                        </Button.Effects>
                    </Button>
                </ContentPage>
                """,
                "namespace Test;\npublic class MultilineButtonEffectPageViewModel { }\npublic class MultilineButtonEffect : Xamarin.Forms.RoutingEffect { public MultilineButtonEffect() : base(\"Test.MultilineButtonEffect\") { } }\n"),

            "TouchEffect" => (
                "TouchEffectPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:touchtracking="clr-namespace:TouchTracking"
                             x:Class="Test.TouchEffectPage">
                    <Grid>
                        <Grid.Effects>
                            <touchtracking:TouchEffect TapAction="OnTapEffectActionAsync" />
                        </Grid.Effects>
                        <Image Source="capture.png" />
                    </Grid>
                </ContentPage>
                """,
                "namespace Test;\npublic class TouchEffectPageViewModel { }\n"),

            "MaterialFrame" => (
                "MaterialFramePage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:sharpnado-views="clr-namespace:Sharpnado.Presentation.Forms.RenderedViews;assembly=Sharpnado.Presentation.Forms"
                             xmlns:local="clr-namespace:Test"
                             x:Class="Test.MaterialFramePage"
                             x:DataType="local:MaterialFramePageViewModel">
                    <sharpnado-views:MaterialFrame Padding="0">
                        <Image Source="{Binding ImageUrl}" Aspect="AspectFill" />
                    </sharpnado-views:MaterialFrame>
                </ContentPage>
                """,
                "namespace Test;\npublic class MaterialFramePageViewModel { public string ImageUrl { get; set; } = \"capture.png\"; }\n"),

            "XamarinMergedDictionaries" => (
                "XamarinMergedDictionariesPage",
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.XamarinMergedDictionariesPage">
                    <Label Text="Accent" TextColor="{StaticResource AccentColor}" FontFamily="{StaticResource BrandonGrotesqueLight}" />
                </ContentPage>
                """,
                "namespace Test;\npublic class XamarinMergedDictionariesPageViewModel { }\n"),

            _ => throw new ArgumentOutOfRangeException(nameof(subject), subject, "Unknown contract subject")
        };

            File.WriteAllText(Path.Combine(mauiDir, pageName + ".xaml"), xaml);
            if (subject.Equals("XamarinMergedDictionaries", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "App.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <Application xmlns="http://xamarin.com/schemas/2014/forms"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.App">
                        <Application.Resources>
                            <ResourceDictionary>
                                <ResourceDictionary.MergedDictionaries>
                                    <local:Colors />
                                    <local:FontStyles />
                                </ResourceDictionary.MergedDictionaries>
                            </ResourceDictionary>
                        </Application.Resources>
                    </Application>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://xamarin.com/schemas/2014/forms"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="AccentColor">#2F4B66</Color>
                    </ResourceDictionary>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "FontStyles.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://xamarin.com/schemas/2014/forms"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <OnPlatform x:Key="BrandonGrotesqueLight" x:TypeArguments="x:String" iOS="BrandonGrotesque-Light" Android="BrandonGrotesque-Light.otf#BrandonGrotesque-Light" />
                    </ResourceDictionary>
                    """);
            }
            if (subject.Equals("StaticCollectionXStatic", StringComparison.Ordinal) ||
                subject.Equals("ApplicationItemTemplate", StringComparison.Ordinal) ||
                subject.Equals("ShellChromeHub", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "App.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:models="clr-namespace:Test"
                                 x:Class="Test.App">
                        <Application.Resources>
                            <ResourceDictionary>
                                <DataTemplate x:Key="AnimalTemplate" x:DataType="models:Animal">
                                    <Grid Padding="16,6" ColumnDefinitions="Auto,*,Auto">
                                        <Image Source="{Binding ImageUrl}" WidthRequest="44" HeightRequest="44" />
                                        <VerticalStackLayout Grid.Column="1">
                                            <Label Text="{Binding Name}" />
                                            <Label Text="{Binding Location}" />
                                        </VerticalStackLayout>
                                        <Label Grid.Column="2" Text="›" />
                                    </Grid>
                                </DataTemplate>
                            </ResourceDictionary>
                        </Application.Resources>
                    </Application>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "CatData.cs"),
                    """
                    namespace Test;
                    public static class CatData
                    {
                        public static System.Collections.Generic.IList<Animal> Cats { get; private set; }
                        static CatData()
                        {
                            Cats = new System.Collections.Generic.List<Animal>();
                            Cats.Add(new Animal { Name = "Abyssinian", Location = "Ethiopia", ImageUrl = "cat.png" });
                        }
                    }
                    """);
            }
            if (subject is "VideoPlayback" or "VideoTransport" or "MediaPickVideo" or "VideoSourceSelection")
            {
                File.WriteAllText(Path.Combine(mauiDir, "App.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:controls="clr-namespace:Test.Controls"
                                 x:Class="Test.App">
                        <Application.Resources>
                            <ResourceDictionary>
                                <controls:UriVideoSource x:Key="BigBuckBunny" Uri="https://example.com/bunny.mp4" />
                                <controls:UriVideoSource x:Key="Sintel" Uri="https://example.com/sintel.mp4" />
                            </ResourceDictionary>
                        </Application.Resources>
                    </Application>
                    """);
                var rawDir = Path.Combine(mauiDir, "Resources", "Raw");
                Directory.CreateDirectory(rawDir);
                File.WriteAllBytes(Path.Combine(rawDir, "AppleVideo.mp4"), [0, 0, 0, 24, 102, 116, 121, 112]);
            }
            if (subject.Equals("TriggersParity", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "App.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.App">
                        <Application.Resources>
                            <Style x:Key="DeviceStateTriggerPageStyle" TargetType="ContentPage">
                                <Setter Property="VisualStateManager.VisualStateGroups">
                                    <VisualStateGroupList>
                                        <VisualStateGroup>
                                            <VisualState x:Name="iOS">
                                                <VisualState.StateTriggers>
                                                    <DeviceStateTrigger Device="iOS" />
                                                </VisualState.StateTriggers>
                                                <VisualState.Setters>
                                                    <Setter Property="BackgroundColor" Value="#D5D1E0" />
                                                </VisualState.Setters>
                                            </VisualState>
                                        </VisualStateGroup>
                                    </VisualStateGroupList>
                                </Setter>
                            </Style>
                            <Style x:Key="OrientationStateTriggerPageStyle" TargetType="ContentPage">
                                <Setter Property="VisualStateManager.VisualStateGroups">
                                    <VisualStateGroupList>
                                        <VisualStateGroup>
                                            <VisualState x:Name="Landscape">
                                                <VisualState.StateTriggers>
                                                    <OrientationStateTrigger Orientation="Landscape" />
                                                </VisualState.StateTriggers>
                                                <VisualState.Setters>
                                                    <Setter Property="BackgroundColor" Value="#D6ECF8" />
                                                </VisualState.Setters>
                                            </VisualState>
                                        </VisualStateGroup>
                                    </VisualStateGroupList>
                                </Setter>
                            </Style>
                        </Application.Resources>
                    </Application>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DataTriggerPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DataTriggerPage">
                        <VerticalStackLayout>
                            <Entry x:Name="entry" Text="" Placeholder="Enter text" />
                            <Button x:Name="button" Text="Save">
                                <Button.Triggers>
                                    <DataTrigger TargetType="Button"
                                                 Binding="{Binding Source={x:Reference entry}, Path=Text.Length}"
                                                 Value="0">
                                        <Setter Property="IsEnabled" Value="False" />
                                    </DataTrigger>
                                </Button.Triggers>
                            </Button>
                        </VerticalStackLayout>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "EventTriggerPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.EventTriggerPage">
                        <Entry Placeholder="Enter a System.Double">
                            <Entry.Triggers>
                                <EventTrigger Event="TextChanged">
                                    <local:NumericValidationTriggerAction />
                                </EventTrigger>
                            </Entry.Triggers>
                        </Entry>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "EnterExitPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.EnterExitPage">
                        <Entry Placeholder="Enter job title" Text="">
                            <Entry.Triggers>
                                <Trigger TargetType="Entry" Property="IsFocused" Value="True">
                                    <Trigger.EnterActions>
                                        <local:FadeTriggerAction StartsFrom="0" />
                                    </Trigger.EnterActions>
                                    <Trigger.ExitActions>
                                        <local:FadeTriggerAction StartsFrom="1" />
                                    </Trigger.ExitActions>
                                </Trigger>
                            </Entry.Triggers>
                        </Entry>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "FadeTriggerAction.cs"),
                    """
                    namespace Test;
                    public class FadeTriggerAction : TriggerAction<VisualElement>
                    {
                        public int StartsFrom { set; get; }
                        protected override void Invoke(VisualElement sender)
                        {
                            sender.Animate("FadeTriggerAction", new Animation((d) =>
                            {
                                var val = StartsFrom == 1 ? d : 1 - d;
                                sender.BackgroundColor = Color.FromRgb(1, val, 1);
                            }),
                            length: 1000,
                            easing: Easing.Linear);
                        }
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "OnClickPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.OnClickPage">
                        <ContentPage.Resources>
                            <Style TargetType="Button">
                                <Style.Triggers>
                                    <EventTrigger Event="Clicked">
                                        <local:VisualElementPopTriggerAction />
                                    </EventTrigger>
                                </Style.Triggers>
                            </Style>
                        </ContentPage.Resources>
                        <Button Text="Do this!" Clicked="OnDoThisClick" />
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "OnClickPage.xaml.cs"),
                    """
                    namespace Test;
                    public partial class OnClickPage : Microsoft.Maui.Controls.ContentPage
                    {
                        async void OnDoThisClick(object sender, EventArgs e)
                        {
                            await DisplayAlertAsync("Do this", "alert displays as well as TriggerAction", "Cool");
                        }
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "StateTriggerPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.StateTriggerPage">
                        <ContentPage.Resources>
                            <Style x:Key="DemoGridStyle" TargetType="Grid">
                                <Setter Property="VisualStateManager.VisualStateGroups">
                                    <VisualStateGroupList>
                                        <VisualStateGroup>
                                            <VisualState x:Name="Checked">
                                                <VisualState.StateTriggers>
                                                    <StateTrigger IsActive="{Binding IsToggled}" />
                                                </VisualState.StateTriggers>
                                                <VisualState.Setters>
                                                    <Setter Property="BackgroundColor" Value="#5B21B6" />
                                                </VisualState.Setters>
                                            </VisualState>
                                        </VisualStateGroup>
                                    </VisualStateGroupList>
                                </Setter>
                            </Style>
                        </ContentPage.Resources>
                        <Grid Style="{StaticResource DemoGridStyle}">
                            <CheckBox IsChecked="{Binding IsToggled}" />
                            <Label Text="Check the CheckBox to modify the Grid background color." MaximumWidthRequest="220" />
                        </Grid>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "AdaptivePage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.AdaptivePage">
                        <ContentPage.Resources>
                            <Style TargetType="StackLayout">
                                <Setter Property="VisualStateManager.VisualStateGroups">
                                    <VisualStateGroupList>
                                        <VisualStateGroup>
                                            <VisualState x:Name="Horizontal">
                                                <VisualState.StateTriggers>
                                                    <AdaptiveTrigger MinWindowWidth="800" />
                                                </VisualState.StateTriggers>
                                                <VisualState.Setters>
                                                    <Setter Property="Orientation" Value="Horizontal" />
                                                </VisualState.Setters>
                                            </VisualState>
                                        </VisualStateGroup>
                                    </VisualStateGroupList>
                                </Setter>
                            </Style>
                        </ContentPage.Resources>
                        <StackLayout>
                            <Label x:Name="widthLabel" />
                            <Label Text="Label 1" />
                        </StackLayout>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "AdaptivePage.xaml.cs"),
                    """
                    namespace Test;
                    public partial class AdaptivePage : Microsoft.Maui.Controls.ContentPage
                    {
                        protected override void OnSizeAllocated(double width, double height)
                        {
                            widthLabel.Text = $"Window width: {width:0}";
                        }
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DevicePage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DevicePage"
                                 Style="{StaticResource DeviceStateTriggerPageStyle}">
                        <Label x:Name="platformLabel" />
                    </ContentPage>
                    """);
            }
            if (subject.Equals("ContentViewRoot", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "AnimalDetailView.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:models="clr-namespace:Test"
                                 x:Class="Test.AnimalDetailView"
                                 x:DataType="models:Animal">
                        <VerticalStackLayout>
                            <Image Source="{Binding ImageUrl}" />
                            <Label Text="{Binding Name}" />
                            <Image Source="globe.png" />
                            <Label Text="{Binding Location}" />
                            <Label Text="ABOUT" />
                            <Label Text="{Binding Details}" />
                        </VerticalStackLayout>
                    </ContentView>
                    """);
            }
            if (subject.Equals("ShellChromeHub", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "DogsPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DogsPage"
                                 Title="Dogs">
                        <Label Text="Dogs" />
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DogsPage.xaml.cs"),
                    "namespace Test;\npublic partial class DogsPage : Microsoft.Maui.Controls.ContentPage { }\n");
                File.WriteAllText(Path.Combine(mauiDir, "AppShell.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <Shell xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                           xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                           xmlns:views="clr-namespace:Test"
                           x:Class="Test.AppShell"
                           FlyoutBackgroundImage="flyout_pattern.png">
                        <FlyoutItem Title="Domestic" FlyoutDisplayOptions="AsMultipleItems">
                            <Tab Title="Domestic" Icon="icon_domestic.png" FlyoutIcon="house_with_garden.png">
                                <ShellContent Route="cats" Title="Cats" Icon="icon_cat.png"
                                              ContentTemplate="{DataTemplate views:CatsPage}" />
                                <ShellContent Route="dogs" Title="Dogs" Icon="icon_dog.png"
                                              ContentTemplate="{DataTemplate views:DogsPage}" />
                            </Tab>
                        </FlyoutItem>
                    </Shell>
                    """);
            }
            if (subject.Equals("ControlTemplateCard", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "OtherCardPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:controls="clr-namespace:Test.Controls"
                                 x:Class="Test.OtherCardPage"
                                 Title="Other">
                        <ContentPage.Resources>
                            <ControlTemplate x:Key="CardViewControlTemplate">
                                <Border Padding="16">
                                    <Label Text="Page local" />
                                </Border>
                            </ControlTemplate>
                        </ContentPage.Resources>
                        <VerticalStackLayout>
                            <controls:CardView CardTitle="Other"
                                               ControlTemplate="{StaticResource CardViewControlTemplate}" />
                        </VerticalStackLayout>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "PeoplePage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 xmlns:controls="clr-namespace:Test.Controls"
                                 x:Class="Test.PeoplePage"
                                 x:DataType="local:PeopleViewModel"
                                 Title="Bind to a viewmodel">
                        <ContentPage.BindingContext>
                            <local:PeopleViewModel />
                        </ContentPage.BindingContext>
                        <ContentPage.Resources>
                            <ControlTemplate x:Key="CardViewControlTemplate">
                                <Border Padding="16">
                                    <Label Text="{Binding CardTitle}" />
                                    <Button Text="Delete"
                                            Command="{Binding Source={RelativeSource AncestorType={x:Type local:PeopleViewModel}}, Path=DeletePersonCommand}"
                                            CommandParameter="{Binding CardTitle}" />
                                </Border>
                            </ControlTemplate>
                            <DataTemplate x:Key="PersonTemplate" x:DataType="local:Person">
                                <controls:CardView BorderColor="#7C5CFF"
                                                   CardTitle="{Binding Name}"
                                                   CardDescription="{Binding Description}"
                                                   ControlTemplate="{StaticResource CardViewControlTemplate}" />
                            </DataTemplate>
                        </ContentPage.Resources>
                        <VerticalStackLayout BindableLayout.ItemsSource="{Binding People}"
                                             BindableLayout.ItemTemplate="{StaticResource PersonTemplate}" />
                    </ContentPage>
                    """);
            }
            if (subject.Equals("DataTemplateHome", StringComparison.Ordinal))
            {
                var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
                Directory.CreateDirectory(stylesDir);
                File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="Violet">#7C5CFF</Color>
                        <Color x:Key="SurfaceLight">#FFFFFF</Color>
                        <Color x:Key="SurfaceDark">#1D1B27</Color>
                        <Color x:Key="OutlineLight">#E3E0EC</Color>
                        <Color x:Key="OutlineDark">#353146</Color>
                        <Color x:Key="TextPrimaryLight">#17151F</Color>
                        <Color x:Key="TextPrimaryDark">#F4F2FA</Color>
                        <Color x:Key="TextSecondaryLight">#5B5670</Color>
                        <Color x:Key="TextSecondaryDark">#ADA8BF</Color>
                        <Color x:Key="TextTertiaryLight">#6B6682</Color>
                        <Color x:Key="TextTertiaryDark">#8C879F</Color>
                    </ResourceDictionary>
                    """);
                File.WriteAllText(Path.Combine(stylesDir, "Styles.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Style TargetType="Label">
                            <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource TextPrimaryLight}, Dark={StaticResource TextPrimaryDark}}" />
                        </Style>
                        <Style x:Key="Headline" TargetType="Label">
                            <Setter Property="FontSize" Value="17" />
                        </Style>
                        <Style x:Key="Caption" TargetType="Label">
                            <Setter Property="FontSize" Value="13" />
                            <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource TextSecondaryLight}, Dark={StaticResource TextSecondaryDark}}" />
                        </Style>
                        <Style x:Key="Card" TargetType="Border">
                            <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource SurfaceLight}, Dark={StaticResource SurfaceDark}}" />
                            <Setter Property="Stroke" Value="{AppThemeBinding Light={StaticResource OutlineLight}, Dark={StaticResource OutlineDark}}" />
                            <Setter Property="StrokeThickness" Value="1" />
                            <Setter Property="StrokeShape" Value="RoundRectangle 18" />
                            <Setter Property="Padding" Value="14" />
                        </Style>
                    </ResourceDictionary>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "MaterialIcons.cs"),
                    """
                    namespace Test;
                    public static class MaterialIcons
                    {
                        public const string Notes = "\ue26c";
                        public const string ViewList = "\ue8ef";
                        public const string Widgets = "\ue75e";
                        public const string AltRoute = "\uf184";
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DemoInfo.cs"),
                    """
                    namespace Test.Models;
                    public record DemoInfo(string Title, string Description, string Glyph, Type Page);
                    """);
                foreach (var page in new[] { "WithoutDataTemplatePage", "WithDataTemplatePage", "WithDataTemplatePageFromType", "WithDataTemplateSelectorPage" })
                {
                    File.WriteAllText(Path.Combine(mauiDir, page + ".xaml"),
                        $"""
                        <?xml version="1.0" encoding="utf-8" ?>
                        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                     x:Class="Test.{page}"
                                     Title="{page}">
                            <Label Text="{page}" />
                        </ContentPage>
                        """);
                }
            }
            if (subject.Equals("DataTemplateLists", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "WithoutDataTemplatePage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.WithoutDataTemplatePage"
                                 Title="No data template">
                        <CollectionView>
                            <CollectionView.ItemsSource>
                                <x:Array Type="{x:Type local:Person}">
                                    <local:Person Name="Steve" Age="21" Location="USA" />
                                    <local:Person Name="John" Age="37" Location="USA" />
                                </x:Array>
                            </CollectionView.ItemsSource>
                        </CollectionView>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "WithoutDataTemplatePage.xaml.cs"),
                    "namespace Test;\npublic partial class WithoutDataTemplatePage : Microsoft.Maui.Controls.ContentPage { }\n");
                File.WriteAllText(Path.Combine(mauiDir, "PersonView.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.PersonView"
                                 x:DataType="local:Person">
                        <Grid ColumnDefinitions="Auto,0.5*,0.2*,0.3*">
                            <Border WidthRequest="44" HeightRequest="44" Background="#0D9488">
                                <Label Text="{x:Static local:MaterialIcons.Person}" FontFamily="MaterialIcons" TextColor="White" />
                            </Border>
                            <Label Grid.Column="1" Text="{Binding Name}" FontAttributes="Bold" />
                            <Label Grid.Column="2" Text="{Binding Age}" />
                            <Label Grid.Column="3" Text="{Binding Location}" />
                        </Grid>
                    </ContentView>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "WithDataTemplatePageFromType.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.WithDataTemplatePageFromType"
                                 Title="Template from a type">
                        <CollectionView>
                            <CollectionView.ItemsSource>
                                <x:Array Type="{x:Type local:Person}">
                                    <local:Person Name="Steve" Age="21" Location="USA" />
                                </x:Array>
                            </CollectionView.ItemsSource>
                            <CollectionView.ItemTemplate>
                                <DataTemplate>
                                    <local:PersonView />
                                </DataTemplate>
                            </CollectionView.ItemTemplate>
                        </CollectionView>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "WithDataTemplatePageFromType.xaml.cs"),
                    "namespace Test;\npublic partial class WithDataTemplatePageFromType : Microsoft.Maui.Controls.ContentPage { }\n");
                File.WriteAllText(Path.Combine(mauiDir, "PersonDataTemplateSelector.cs"),
                    """
                    namespace Test;
                    public class PersonDataTemplateSelector : Microsoft.Maui.Controls.DataTemplateSelector
                    {
                        public DataTemplate ValidTemplate { get; set; }
                        public DataTemplate InvalidTemplate { get; set; }
                        protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
                        {
                            return ((Person)item).DateOfBirth.Year >= 1980 ? ValidTemplate : InvalidTemplate;
                        }
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "WithDataTemplateSelectorPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:local="clr-namespace:Test"
                                 x:Class="Test.WithDataTemplateSelectorPage"
                                 Title="Template selector">
                        <ContentPage.Resources>
                            <DataTemplate x:Key="validPersonTemplate" x:DataType="local:Person">
                                <Grid ColumnDefinitions="Auto,*,Auto" RowDefinitions="Auto,Auto">
                                    <Border Grid.RowSpan="2" WidthRequest="44" HeightRequest="44" Background="#16A34A">
                                        <Label Text="{x:Static local:MaterialIcons.Check}" FontFamily="MaterialIcons" TextColor="White" />
                                    </Border>
                                    <Label Grid.Column="1" Text="{Binding Name}" TextColor="#16A34A" FontAttributes="Bold" />
                                    <Label Grid.Row="1" Grid.Column="1" Text="{Binding Location}" TextColor="#16A34A" />
                                    <Label Grid.Column="2" Grid.RowSpan="2" Text="{Binding DateOfBirth, StringFormat='{0:d}'}" VerticalOptions="Center" />
                                </Grid>
                            </DataTemplate>
                            <DataTemplate x:Key="invalidPersonTemplate" x:DataType="local:Person">
                                <Grid ColumnDefinitions="Auto,*,Auto" RowDefinitions="Auto,Auto">
                                    <Border Grid.RowSpan="2" WidthRequest="44" HeightRequest="44" Background="#F43F5E">
                                        <Label Text="{x:Static local:MaterialIcons.Close}" FontFamily="MaterialIcons" TextColor="White" />
                                    </Border>
                                    <Label Grid.Column="1" Text="{Binding Name}" TextColor="#F43F5E" FontAttributes="Bold" />
                                    <Label Grid.Row="1" Grid.Column="1" Text="{Binding Location}" TextColor="#F43F5E" />
                                    <Label Grid.Column="2" Grid.RowSpan="2" Text="{Binding DateOfBirth, StringFormat='{0:d}'}" VerticalOptions="Center" />
                                </Grid>
                            </DataTemplate>
                            <local:PersonDataTemplateSelector x:Key="personDataTemplateSelector"
                                                              ValidTemplate="{StaticResource validPersonTemplate}"
                                                              InvalidTemplate="{StaticResource invalidPersonTemplate}" />
                        </ContentPage.Resources>
                        <CollectionView ItemTemplate="{StaticResource personDataTemplateSelector}" />
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "WithDataTemplateSelectorPage.xaml.cs"),
                    """
                    namespace Test;
                    public partial class WithDataTemplateSelectorPage : Microsoft.Maui.Controls.ContentPage
                    {
                        public WithDataTemplateSelectorPage()
                        {
                            var people = new System.Collections.Generic.List<Person>
                            {
                                new Person { Name = "Kath", DateOfBirth = new DateTime(1985, 11, 20), Location = "France" },
                                new Person { Name = "Steve", DateOfBirth = new DateTime(1975, 1, 15), Location = "USA" }
                            };
                        }
                    }
                    """);
            }
            if (subject.Equals("LocalizedResxStrings", StringComparison.Ordinal))
            {
                var stringsDir = Path.Combine(mauiDir, "Resources", "Strings");
                Directory.CreateDirectory(stringsDir);
                File.WriteAllText(Path.Combine(stringsDir, "AppResources.resx"),
                    """
                    <?xml version="1.0" encoding="utf-8"?>
                    <root>
                      <data name="NotesTitle" xml:space="preserve"><value>Notes</value></data>
                      <data name="NotesPlaceholder" xml:space="preserve"><value>e.g. Get Milk</value></data>
                      <data name="AddButton" xml:space="preserve"><value>Add Note</value></data>
                      <data name="SettingsTitle" xml:space="preserve"><value>Settings</value></data>
                    </root>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "MaterialIcons.cs"),
                    """
                    namespace Test;
                    public static class MaterialIcons
                    {
                        public const string FormatTextdirectionRToL = "\ue248";
                        public const string Language = "\ue894";
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "SettingsPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.SettingsPage"
                                 Title="Settings">
                        <ScrollView>
                            <Switch Toggled="OnRTLToggled" />
                        </ScrollView>
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "SettingsPage.xaml.cs"),
                    """
                    namespace Test;
                    public partial class SettingsPage : Microsoft.Maui.Controls.ContentPage
                    {
                        public SettingsPage() { InitializeComponent(); }
                        void OnRTLToggled(object sender, ToggledEventArgs e)
                        {
                            FlowDirection = e.Value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                        }
                    }
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"),
                    """
                    namespace Test;
                    public partial class App : Microsoft.Maui.Controls.Application
                    {
                        protected override Window CreateWindow(IActivationState? activationState)
                            => new Window(new NavigationPage(new LocalizedPage()));
                    }
                    """);
                var flagDir = Path.Combine(mauiDir, "Platforms", "MacCatalyst", "Resources", "en.lproj");
                Directory.CreateDirectory(flagDir);
                var png = Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
                File.WriteAllBytes(Path.Combine(flagDir, "flag.png"), png);
            }
            if (subject.Equals("PageScopedImplicitButton", StringComparison.Ordinal) ||
                subject.Equals("ButtonDisabledChrome", StringComparison.Ordinal) ||
                subject.Equals("ButtonPressedChrome", StringComparison.Ordinal))
            {
                var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
                Directory.CreateDirectory(stylesDir);
                File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="PrimaryLight">#512BD4</Color>
                        <Color x:Key="PrimaryDark">#A893FF</Color>
                        <Color x:Key="PrimaryPressedLight">#3E1DB0</Color>
                        <Color x:Key="PrimaryPressedDark">#C2B3FF</Color>
                        <Color x:Key="OnPrimaryLight">#FFFFFF</Color>
                        <Color x:Key="OnPrimaryDark">#1B0C52</Color>
                        <Color x:Key="PrimaryContainerLight">#ECE7FF</Color>
                        <Color x:Key="PrimaryContainerDark">#2D2363</Color>
                        <Color x:Key="OnPrimaryContainerLight">#2A1077</Color>
                        <Color x:Key="OnPrimaryContainerDark">#E5DEFF</Color>
                        <Color x:Key="SurfaceVariantLight">#EFEDF6</Color>
                        <Color x:Key="SurfaceVariantDark">#2A2737</Color>
                        <Color x:Key="TextDisabledLight">#B3AEC2</Color>
                        <Color x:Key="TextDisabledDark">#5A566B</Color>
                    </ResourceDictionary>
                    """);
                File.WriteAllText(Path.Combine(stylesDir, "Styles.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Style x:Key="PrimaryButton" TargetType="Button">
                            <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource OnPrimaryLight}, Dark={StaticResource OnPrimaryDark}}" />
                            <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource PrimaryLight}, Dark={StaticResource PrimaryDark}}" />
                            <Setter Property="FontSize" Value="16" />
                            <Setter Property="CornerRadius" Value="14" />
                            <Setter Property="Padding" Value="20,12" />
                            <Setter Property="VisualStateManager.VisualStateGroups">
                                <VisualStateGroupList>
                                    <VisualStateGroup x:Name="CommonStates">
                                        <VisualState x:Name="Pressed">
                                            <VisualState.Setters>
                                                <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource PrimaryPressedLight}, Dark={StaticResource PrimaryPressedDark}}" />
                                            </VisualState.Setters>
                                        </VisualState>
                                        <VisualState x:Name="Disabled">
                                            <VisualState.Setters>
                                                <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource TextDisabledLight}, Dark={StaticResource TextDisabledDark}}" />
                                                <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource SurfaceVariantLight}, Dark={StaticResource SurfaceVariantDark}}" />
                                            </VisualState.Setters>
                                        </VisualState>
                                    </VisualStateGroup>
                                </VisualStateGroupList>
                            </Setter>
                        </Style>
                        <Style TargetType="Button" BasedOn="{StaticResource PrimaryButton}" />
                        <Style x:Key="TonalButton" TargetType="Button" BasedOn="{StaticResource PrimaryButton}">
                            <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource OnPrimaryContainerLight}, Dark={StaticResource OnPrimaryContainerDark}}" />
                            <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource PrimaryContainerLight}, Dark={StaticResource PrimaryContainerDark}}" />
                            <Setter Property="VisualStateManager.VisualStateGroups">
                                <VisualStateGroupList>
                                    <VisualStateGroup x:Name="CommonStates">
                                        <VisualState x:Name="Pressed">
                                            <VisualState.Setters>
                                                <Setter Property="Opacity" Value="0.7" />
                                            </VisualState.Setters>
                                        </VisualState>
                                        <VisualState x:Name="Disabled">
                                            <VisualState.Setters>
                                                <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource TextDisabledLight}, Dark={StaticResource TextDisabledDark}}" />
                                                <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource SurfaceVariantLight}, Dark={StaticResource SurfaceVariantDark}}" />
                                            </VisualState.Setters>
                                        </VisualState>
                                    </VisualStateGroup>
                                </VisualStateGroupList>
                            </Setter>
                        </Style>
                    </ResourceDictionary>
                    """);
            }
            if (subject.Equals("PageScopedImplicitButton", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "DecimalKeypadPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DecimalKeypadPage"
                                 Title="Decimal keypad">
                        <ContentPage.Resources>
                            <Style TargetType="Button" BasedOn="{StaticResource TonalButton}">
                                <Setter Property="FontSize" Value="28" />
                                <Setter Property="HeightRequest" Value="64" />
                                <Setter Property="Padding" Value="0" />
                            </Style>
                        </ContentPage.Resources>
                        <Button Text="7" />
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DecimalKeypadPage.xaml.cs"),
                    "namespace Test;\npublic partial class DecimalKeypadPage : Microsoft.Maui.Controls.ContentPage { }\n");
            }

            if (subject.Equals("HslColorSelector", StringComparison.Ordinal) ||
                subject.Equals("RgbColorSelector", StringComparison.Ordinal))
            {
                var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
                Directory.CreateDirectory(stylesDir);
                File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="PrimaryLight">#512BD4</Color>
                        <Color x:Key="PrimaryDark">#A893FF</Color>
                        <Color x:Key="OutlineStrongLight">#948EA8</Color>
                        <Color x:Key="OutlineStrongDark">#6E6982</Color>
                    </ResourceDictionary>
                    """);
                File.WriteAllText(Path.Combine(stylesDir, "Styles.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Style TargetType="Slider">
                            <Setter Property="MinimumTrackColor" Value="{AppThemeBinding Light={StaticResource PrimaryLight}, Dark={StaticResource PrimaryDark}}" />
                            <Setter Property="MaximumTrackColor" Value="{AppThemeBinding Light={StaticResource OutlineStrongLight}, Dark={StaticResource OutlineStrongDark}}" />
                            <Setter Property="ThumbColor" Value="{AppThemeBinding Light={StaticResource PrimaryLight}, Dark={StaticResource PrimaryDark}}" />
                        </Style>
                    </ResourceDictionary>
                    """);
            }
            if (subject.Equals("DataBindingHome", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "DetailPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DetailPage"
                                 Title="Detail">
                        <Label Text="Detail" />
                    </ContentPage>
                    """);
                File.WriteAllText(Path.Combine(mauiDir, "DemoCatalog.cs"),
                    """
                    namespace Test.Models;
                    public class DemoCategory
                    {
                        public DemoCategory(string name, string accent) { Name = name; Accent = accent; }
                        public string Name { get; }
                        public string Accent { get; }
                    }
                    public class DemoInfo
                    {
                        public DemoInfo(string title, string description, string glyph, Type pageType, DemoCategory category)
                        {
                            Title = title; Description = description; Glyph = glyph; PageType = pageType; Category = category;
                        }
                        public string Title { get; }
                        public string Description { get; }
                        public string Glyph { get; }
                        public Type PageType { get; }
                        public DemoCategory Category { get; }
                    }
                    public class DemoGroup : List<DemoInfo>
                    {
                        public DemoGroup(DemoCategory category, IEnumerable<DemoInfo> demos) : base(demos) { Category = category; }
                        public DemoCategory Category { get; }
                        public string Name => Category.Name;
                    }
                    public static class DemoCatalog
                    {
                        public static IReadOnlyList<DemoInfo> Demos { get; }
                        static DemoCatalog()
                        {
                            var basics = new DemoCategory("Basic bindings", AccentColor("Blue"));
                            var compiled = new DemoCategory("Compiled bindings", AccentColor("DeepViolet"));
                            Demos =
                            [
                                new("Code binding", "SetBinding with a BindingContext", MaterialIcons.Code, typeof(DetailPage), basics),
                                new("Compiled color selector", "x:DataType on the page", MaterialIcons.Bolt, typeof(DetailPage), compiled),
                            ];
                        }
                        static string AccentColor(string key) => key;
                    }
                    public static class MaterialIcons
                    {
                        public const string Code = "\ue86f";
                        public const string Bolt = "\uea0b";
                    }
                    """);
            }
            if (subject.Equals("ControlTemplateHome", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "DetailPage.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 x:Class="Test.DetailPage"
                                 Title="Detail">
                        <Label Text="Detail" />
                    </ContentPage>
                    """);
            }
        // Code-behind fixtures (demos / FadeToAsync / RotateToAsync / ColorTo / BugBoard); others write ViewModel.cs.
        if (subject.Equals("ControlTemplateHome", StringComparison.Ordinal) ||
            subject.Equals("ControlTemplateCard", StringComparison.Ordinal) ||
            subject.Equals("ControlTemplateChrome", StringComparison.Ordinal) ||
            subject.Equals("AnimationsHome", StringComparison.Ordinal) ||
            subject.Equals("DataTemplateHome", StringComparison.Ordinal) ||
            subject.Equals("DataTemplateLists", StringComparison.Ordinal) ||
            subject.Equals("DataBindingHome", StringComparison.Ordinal) ||
            subject.Equals("FadeToAsync", StringComparison.Ordinal) ||
            subject.Equals("RotateToAsync", StringComparison.Ordinal) ||
            subject.Equals("ColorTo", StringComparison.Ordinal) ||
            subject.Equals("BugBoard", StringComparison.Ordinal) ||
            subject.Equals("LifeBoard", StringComparison.Ordinal) ||
            subject.Equals("InsertPageBeforeNavStack", StringComparison.Ordinal) ||
            subject.Equals("PushPopNavStack", StringComparison.Ordinal) ||
            subject.Equals("LoginFlowLook", StringComparison.Ordinal) ||
            subject.Equals("PushModalPage", StringComparison.Ordinal) ||
            subject.Equals("VerticalOptionsCenter", StringComparison.Ordinal) ||
            subject.Equals("AutoStarAutoGridRow", StringComparison.Ordinal) ||
            subject.Equals("GridMixedTracks", StringComparison.Ordinal) ||
            subject.Equals("LabelColorResourceName", StringComparison.Ordinal) ||
            subject.Equals("ButtonClickCounter", StringComparison.Ordinal) ||
            subject.Equals("EditorMultiline", StringComparison.Ordinal) ||
            subject.Equals("ImageButtonClickCounter", StringComparison.Ordinal) ||
            subject.Equals("PickerColorItems", StringComparison.Ordinal) ||
            subject.Equals("RadioButtonChoiceLabels", StringComparison.Ordinal) ||
            subject.Equals("SearchBarPropertySearch", StringComparison.Ordinal) ||
            subject.Equals("SliderValueLabel", StringComparison.Ordinal) ||
            subject.Equals("StepperValueLabel", StringComparison.Ordinal) ||
            subject.Equals("SwitchIsToggledLabel", StringComparison.Ordinal) ||
            subject.Equals("CheckBoxIsCheckedLabel", StringComparison.Ordinal) ||
            subject.Equals("DatePickerUnboundFormat", StringComparison.Ordinal) ||
            subject.Equals("TimePickerUnboundFormat", StringComparison.Ordinal) ||
            subject.Equals("ActivityIndicatorRunningSwitch", StringComparison.Ordinal) ||
            subject.Equals("ProgressBarTimerDemo", StringComparison.Ordinal) ||
            subject.Equals("CarouselAnimalCards", StringComparison.Ordinal) ||
            subject.Equals("CollectionViewGridSpan", StringComparison.Ordinal) ||
            subject.Equals("IndicatorCarouselDemo", StringComparison.Ordinal) ||
            subject.Equals("RefreshViewDemo", StringComparison.Ordinal) ||
            subject.Equals("SwipeViewDemo", StringComparison.Ordinal) ||
            subject.Equals("EllipseDemo", StringComparison.Ordinal) ||
            subject.Equals("GraphicsViewDemo", StringComparison.Ordinal) ||
            subject.Equals("LineDemo", StringComparison.Ordinal) ||
            subject.Equals("PolygonDemo", StringComparison.Ordinal) ||
            subject.Equals("PolylineDemo", StringComparison.Ordinal) ||
            subject.Equals("FlyoutPageNamedColor", StringComparison.Ordinal) ||
            subject.Equals("NavigationPageDemoPush", StringComparison.Ordinal) ||
            subject.Equals("WebViewDemo", StringComparison.Ordinal) ||
            subject.Equals("TabbedPageNamedColor", StringComparison.Ordinal) ||
            subject.Equals("SizedCardZeroPadding", StringComparison.Ordinal) ||
            subject.Equals("BoxViewFilledRectangle", StringComparison.Ordinal) ||
            subject.Equals("BorderAsymmetricCorner", StringComparison.Ordinal) ||
            subject.Equals("FlexLayoutColumnCard", StringComparison.Ordinal) ||
            subject.Equals("AbsoluteLayout", StringComparison.Ordinal) ||
            subject.Equals("BlazorWebView", StringComparison.Ordinal) ||
            subject.Equals("ModalPageChrome", StringComparison.Ordinal) ||
            subject.Equals("VideoTransport", StringComparison.Ordinal) ||
            subject.Equals("MediaPickVideo", StringComparison.Ordinal) ||
            subject.Equals("VideoSourceSelection", StringComparison.Ordinal) ||
            subject.Equals("LocalizedResxStrings", StringComparison.Ordinal))
        {
            if (subject.Equals("AutoStarAutoGridRow", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, "RowPage.xaml.cs"),
                    "namespace Test;\npublic partial class RowPage : Microsoft.Maui.Controls.ContentPage { }\n");
                File.WriteAllText(Path.Combine(mauiDir, "RowPageViewModel.cs"), vm);
            }
            else if (subject.Equals("ButtonClickCounter", StringComparison.Ordinal) ||
                     subject.Equals("ImageButtonClickCounter", StringComparison.Ordinal) ||
                     subject.Equals("RadioButtonChoiceLabels", StringComparison.Ordinal) ||
                     subject.Equals("SearchBarPropertySearch", StringComparison.Ordinal) ||
                     subject.Equals("SliderValueLabel", StringComparison.Ordinal) ||
                     subject.Equals("StepperValueLabel", StringComparison.Ordinal) ||
                     subject.Equals("SwitchIsToggledLabel", StringComparison.Ordinal) ||
                     subject.Equals("CheckBoxIsCheckedLabel", StringComparison.Ordinal) ||
                     subject.Equals("DatePickerUnboundFormat", StringComparison.Ordinal) ||
                     subject.Equals("TimePickerUnboundFormat", StringComparison.Ordinal) ||
                     subject.Equals("ActivityIndicatorRunningSwitch", StringComparison.Ordinal) ||
                     subject.Equals("ProgressBarTimerDemo", StringComparison.Ordinal) ||
                     subject.Equals("CarouselAnimalCards", StringComparison.Ordinal) ||
                     subject.Equals("CollectionViewGridSpan", StringComparison.Ordinal) ||
                     subject.Equals("IndicatorCarouselDemo", StringComparison.Ordinal) ||
                     subject.Equals("RefreshViewDemo", StringComparison.Ordinal) ||
                     subject.Equals("SwipeViewDemo", StringComparison.Ordinal) ||
                     subject.Equals("EllipseDemo", StringComparison.Ordinal) ||
                     subject.Equals("GraphicsViewDemo", StringComparison.Ordinal) ||
                     subject.Equals("LineDemo", StringComparison.Ordinal) ||
                     subject.Equals("PolygonDemo", StringComparison.Ordinal) ||
                     subject.Equals("PolylineDemo", StringComparison.Ordinal) ||
                     subject.Equals("FlyoutPageNamedColor", StringComparison.Ordinal) ||
                     subject.Equals("NavigationPageDemoPush", StringComparison.Ordinal) ||
                     subject.Equals("WebViewDemo", StringComparison.Ordinal) ||
                     subject.Equals("TabbedPageNamedColor", StringComparison.Ordinal) ||
                     subject.Equals("BoxViewFilledRectangle", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.Combine(mauiDir, pageName + ".xaml.cs"), vm);
            }
            else
                File.WriteAllText(Path.Combine(mauiDir, pageName + ".xaml.cs"), vm);

            if (subject.Equals("LabelColorResourceName", StringComparison.Ordinal))
            {
                var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
                Directory.CreateDirectory(stylesDir);
                File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="Green">#16A34A</Color>
                        <Color x:Key="Blue">#3B82F6</Color>
                    </ResourceDictionary>
                    """);
            }

            if (subject.Equals("BoxViewFilledRectangle", StringComparison.Ordinal))
            {
                var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
                Directory.CreateDirectory(stylesDir);
                File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                    """
                    <?xml version="1.0" encoding="utf-8" ?>
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                        <Color x:Key="Sky">#0284C7</Color>
                    </ResourceDictionary>
                    """);
            }
        }
        else
            File.WriteAllText(Path.Combine(mauiDir, pageName.Replace("Page", "ViewModel") + ".cs"), vm);

        if (subject.Equals("CardViewExpander", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, pageName + ".xaml.cs"),
                """
                namespace Test;
                public partial class MultiBindingPage
                {
                    void OnTapGestureRecognized(object sender, System.EventArgs e)
                    {
                        var expanderGrid = sender as Expander;
                        expanderGrid.IsExpanded = !expanderGrid.IsExpanded;
                        expanderGrid.IsVisible = false;
                    }
                }
                """);
        }

        if (subject.Equals("LoginFlowLook", StringComparison.Ordinal))
        {
            var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
            Directory.CreateDirectory(stylesDir);
            File.WriteAllText(Path.Combine(stylesDir, "Styles.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                    <Style TargetType="Label">
                        <Setter Property="TextColor" Value="#17151F" />
                        <Setter Property="FontFamily" Value="InterRegular" />
                        <Setter Property="FontSize" Value="16" />
                    </Style>
                    <Style x:Key="Title1" TargetType="Label">
                        <Setter Property="FontFamily" Value="InterBold" />
                        <Setter Property="FontSize" Value="28" />
                    </Style>
                    <Style x:Key="Eyebrow" TargetType="Label">
                        <Setter Property="FontFamily" Value="InterSemiBold" />
                        <Setter Property="FontSize" Value="12" />
                        <Setter Property="TextTransform" Value="Uppercase" />
                        <Setter Property="TextColor" Value="#512BD4" />
                    </Style>
                    <Style x:Key="SectionHeader" TargetType="Label">
                        <Setter Property="FontFamily" Value="InterSemiBold" />
                        <Setter Property="FontSize" Value="13" />
                        <Setter Property="TextTransform" Value="Uppercase" />
                    </Style>
                    <Style x:Key="Icon" TargetType="Label">
                        <Setter Property="FontFamily" Value="MaterialIcons" />
                    </Style>
                    <Style x:Key="DemoLayout" TargetType="Grid">
                        <Setter Property="Padding" Value="20,8,20,24" />
                        <Setter Property="RowSpacing" Value="16" />
                    </Style>
                </ResourceDictionary>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "Constants.cs"),
                """
                namespace Test;
                public static class Constants
                {
                    public const string Username = "Xamarin";
                    public const string Password = "password";
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "MaterialIcons.cs"),
                """
                namespace Test;
                public static class MaterialIcons
                {
                    public const string Key = "\ue73c";
                }
                """);
        }

        if (subject.Equals("FlyoutDetailToolbar", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "MenuView.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MenuView"
                             Title="Menu">
                    <Label Text="Menu" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "HomeView.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.HomeView"
                             Title="Home">
                    <ContentPage.ToolbarItems>
                        <ToolbarItem Text="OpenDoor" IconImageSource="ic_card.png" Command="{Binding OpenDoorCommand}" />
                    </ContentPage.ToolbarItems>
                    <Label Text="Home" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "HomeView.xaml.cs"),
                """
                namespace Test;
                public partial class HomeView : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnNext(object? sender, System.EventArgs e) =>
                        await Navigation.PushAsync(new MenuView());
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"),
                """
                namespace Test;
                public partial class App : Microsoft.Maui.Controls.Application
                {
                    protected override Microsoft.Maui.Controls.Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
                        => new Microsoft.Maui.Controls.Window(new MainView());
                }
                """);
        }

        if (subject.Equals("ListViewTwoWaySelectedItem", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "BookingView.xaml.cs"),
                "namespace Test;\npublic partial class BookingView : Microsoft.Maui.Controls.ContentPage { }\n");
            File.WriteAllText(Path.Combine(mauiDir, "BookingViewModel.cs"), vm);
            File.WriteAllText(Path.Combine(mauiDir, "BookingCalendarView.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BookingCalendarView">
                    <Label Text="Calendar" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "BookingCalendarView.xaml.cs"),
                "namespace Test;\npublic partial class BookingCalendarView : Microsoft.Maui.Controls.ContentPage { }\n");
        }

        if (subject.Equals("ListViewItemTappedCommand", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "BookingHotelsView.xaml.cs"),
                "namespace Test;\npublic partial class BookingHotelsView : Microsoft.Maui.Controls.ContentPage { }\n");
            File.WriteAllText(Path.Combine(mauiDir, "BookingHotelsViewModel.cs"), vm);
            File.WriteAllText(Path.Combine(mauiDir, "BookingHotelView.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.BookingHotelView">
                    <Label Text="Hotel" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "BookingHotelView.xaml.cs"),
                "namespace Test;\npublic partial class BookingHotelView : Microsoft.Maui.Controls.ContentPage { }\n");
        }

        if (subject.Equals("ConstructorSetsBoolDefault", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "HotelPage.xaml.cs"),
                "namespace Test;\npublic partial class HotelPage : Microsoft.Maui.Controls.ContentPage { }\n");
            File.WriteAllText(Path.Combine(mauiDir, "HotelPageViewModel.cs"), vm);
        }

        if (subject.Equals("ShowConfirmBooking", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "HotelPage.xaml.cs"),
                "namespace Test;\npublic partial class HotelPage : Microsoft.Maui.Controls.ContentPage { }\n");
            File.WriteAllText(Path.Combine(mauiDir, "HotelPageViewModel.cs"), vm);
            File.WriteAllText(Path.Combine(mauiDir, "MainView.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MainView">
                    <Label Text="Home" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "MainView.xaml.cs"),
                "namespace Test;\npublic partial class MainView : Microsoft.Maui.Controls.ContentPage { }\n");
            File.WriteAllText(Path.Combine(mauiDir, "MainViewModel.cs"),
                "namespace Test;\npublic class MainViewModel { }\n");
        }

        if (subject.Equals("PushModalPage", StringComparison.Ordinal) ||
            subject.Equals("ModalPageChrome", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "DetailPage.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.DetailPage">
                    <VerticalStackLayout>
                        <Label Text="{Binding Name}" />
                        <Button Text="Dismiss" Clicked="OnDismissButtonClicked" />
                    </VerticalStackLayout>
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "DetailPage.xaml.cs"),
                """
                namespace Test;
                public partial class DetailPage : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnDismissButtonClicked(object? sender, System.EventArgs e)
                    {
                        await Navigation.PopModalAsync();
                    }
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "Contact.cs"),
                """
                namespace Test;
                public class Contact
                {
                    public string Name { get; set; } = "";
                    public int Age { get; set; }
                }
                """);
            File.AppendAllText(Path.Combine(mauiDir, "MainPage.xaml.cs"),
                """

                namespace Test
                {
                    public partial class MainPage
                    {
                        void Seed()
                        {
                            var contacts = new System.Collections.Generic.List<Contact>();
                            contacts.Add(new Contact { Name = "Jane Doe", Age = 30 });
                        }
                    }
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"),
                """
                namespace Test;
                public partial class App : Microsoft.Maui.Controls.Application
                {
                    protected override Window CreateWindow(IActivationState? activationState)
                        => new Window(new MainPage());
                }
                """);
        }

        if (subject.Equals("InsertPageBeforeNavStack", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "MainPage.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.MainPage"
                             Title="Main Page">
                    <Label Text="Welcome" />
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"),
                """
                namespace Test;
                public partial class App : Microsoft.Maui.Controls.Application
                {
                    protected override Window CreateWindow(IActivationState? activationState)
                        => new Window(new NavigationPage(new LoginPage()));
                }
                """);
        }

        if (subject.Equals("PushPopNavStack", StringComparison.Ordinal))
        {
            File.WriteAllText(Path.Combine(mauiDir, "SecondPage.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             x:Class="Test.SecondPage"
                             Title="Second Page">
                    <VerticalStackLayout>
                        <Label Text="{Binding Name}" />
                        <Button Text="Previous Page" Clicked="OnNavigateButtonClicked" />
                    </VerticalStackLayout>
                </ContentPage>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "SecondPage.xaml.cs"),
                """
                namespace Test;
                public partial class SecondPage : Microsoft.Maui.Controls.ContentPage
                {
                    async void OnNavigateButtonClicked(object? sender, EventArgs e)
                        => await Navigation.PopAsync();
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "Contact.cs"),
                """
                namespace Test;
                public class Contact
                {
                    public string Name { get; set; } = "";
                    public int Age { get; set; }
                    public string Occupation { get; set; } = "";
                    public string Country { get; set; } = "";
                }
                """);
            File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"),
                """
                namespace Test;
                public partial class App : Microsoft.Maui.Controls.Application
                {
                    protected override Window CreateWindow(IActivationState? activationState)
                        => new Window(new NavigationPage(new MainPage(DateTime.Now.ToString("u"))));
                }
                """);
        }

        if (subject.Equals("FadeToAsync", StringComparison.Ordinal) ||
            subject.Equals("RotateToAsync", StringComparison.Ordinal))
        {
            var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
            Directory.CreateDirectory(stylesDir);
            File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                    <Color x:Key="PrimaryLight">#512BD4</Color>
                    <Color x:Key="PrimaryDark">#AC9FF0</Color>
                    <Color x:Key="OnPrimaryLight">#FFFFFF</Color>
                    <Color x:Key="OnPrimaryDark">#1C1C1E</Color>
                    <Color x:Key="SurfaceLight">#FFFFFF</Color>
                    <Color x:Key="SurfaceDark">#1C1C1E</Color>
                    <Color x:Key="OutlineLight">#E3E0EC</Color>
                    <Color x:Key="OutlineDark">#3A3A3C</Color>
                </ResourceDictionary>
                """);
            File.WriteAllText(Path.Combine(stylesDir, "Styles.xaml"),
                """
                <?xml version="1.0" encoding="utf-8" ?>
                <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                    <Style x:Key="DemoSurface" TargetType="Border">
                        <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource SurfaceLight}, Dark={StaticResource SurfaceDark}}" />
                        <Setter Property="Stroke" Value="{AppThemeBinding Light={StaticResource OutlineLight}, Dark={StaticResource OutlineDark}}" />
                        <Setter Property="StrokeThickness" Value="1" />
                        <Setter Property="StrokeShape" Value="RoundRectangle 24" />
                        <Setter Property="Padding" Value="20" />
                    </Style>
                    <Style x:Key="PrimaryButton" TargetType="Button">
                        <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource OnPrimaryLight}, Dark={StaticResource OnPrimaryDark}}" />
                        <Setter Property="Background" Value="{AppThemeBinding Light={StaticResource PrimaryLight}, Dark={StaticResource PrimaryDark}}" />
                        <Setter Property="FontSize" Value="16" />
                        <Setter Property="CornerRadius" Value="14" />
                        <Setter Property="Padding" Value="20,12" />
                    </Style>
                    <Style TargetType="Button" BasedOn="{StaticResource PrimaryButton}" />
                    <RadialGradientBrush x:Key="StageGlow">
                        <GradientStop Color="#59EC4899" Offset="0" />
                        <GradientStop Color="#00EC4899" Offset="1" />
                    </RadialGradientBrush>
                </ResourceDictionary>
                """);
            var imgDir = Path.Combine(mauiDir, "Resources", "Images", "Emoji");
            Directory.CreateDirectory(imgDir);
            // Minimal valid 1x1 PNG so asset copy has ghost.png
            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
            File.WriteAllBytes(Path.Combine(imgDir, "ghost.png"), png);
        }
    }

    private static (string PageName, string Xaml, string Vm) BehaviorEntryPage(
        string pageStem,
        string behaviorType)
    {
        var pageName = pageStem + "Page";
        var vmName = pageStem + "ViewModel";
        var xaml = $$"""
            <?xml version="1.0" encoding="utf-8" ?>
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
                         xmlns:local="clr-namespace:Test"
                         x:Class="Test.{{pageName}}"
                         x:DataType="local:{{vmName}}">
                <Entry Placeholder="{{behaviorType}}">
                    <Entry.Behaviors>
                        <mct:{{behaviorType}} />
                    </Entry.Behaviors>
                </Entry>
            </ContentPage>
            """;
        var vm = $"namespace Test;\npublic partial class {vmName} {{ }}\n";
        return (pageName, xaml, vm);
    }

    [Fact]
    public void Remigrate_writes_ios_and_windows_age_signal_bindings()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-age-signals-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "maui");
        var outDir = Path.Combine(root, "out");
        Directory.CreateDirectory(mauiDir);
        File.WriteAllText(Path.Combine(mauiDir, "App.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net9.0</TargetFramework><UseMaui>true</UseMaui></PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Xamarin.Google.Android.Play.Age.Signals" Version="0.0.2" />
              </ItemGroup>
            </Project>
            """);
        Directory.CreateDirectory(Path.Combine(mauiDir, "Services"));
        File.WriteAllText(Path.Combine(mauiDir, "Services", "AgeSignalService.iOS.cs"), "namespace Test; public partial class AgeSignalService { }");
        File.WriteAllText(Path.Combine(mauiDir, "Services", "AgeSignalService.Windows.cs"), "namespace Test; public partial class AgeSignalService { }");
        File.WriteAllText(Path.Combine(mauiDir, "MainPage.xaml"),
            """
            <?xml version="1.0" encoding="utf-8" ?>
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.MainPage">
                <Label Text="Age" />
            </ContentPage>
            """);

        try
        {
            var result = MauiMigrator.Migrate(mauiDir, outDir);
            Assert.True(result.GeneratedFiles.Count > 0);

            foreach (var relative in MauiBehaviorRemigrateContracts.AgeSignalsPlatformFiles)
            {
                var path = Path.Combine(outDir, relative);
                Assert.True(File.Exists(path), path);
            }

            var ios = File.ReadAllText(Path.Combine(outDir, "Platforms", "iOS", "AgeSignalsNative.ios.st"));
            var win = File.ReadAllText(Path.Combine(outDir, "Platforms", "Windows", "AgeSignalsNative.win.st"));
            var interop = File.ReadAllText(Path.Combine(outDir, "talkdsl.interop.json"));
            var swift = File.ReadAllText(Path.Combine(outDir, "Platforms", "iOS", "AgeSignalsAppleBridge.swift"));
            var csharp = File.ReadAllText(Path.Combine(outDir, "Platforms", "Windows", "AgeSignalsWindowsBridge.cs"));

            Assert.Contains("AgeSignalsAppleBridge checkAgeSignals", ios, StringComparison.Ordinal);
            Assert.Contains("AgeSignalsWindowsBridge checkAgeSignals", win, StringComparison.Ordinal);
            Assert.Contains("AgeSignalsAppleBridge.checkAgeSignals()", interop, StringComparison.Ordinal);
            Assert.Contains("AgeSignalsMauiServiceAdapter.Check()", interop, StringComparison.Ordinal);
            var playAt = interop.IndexOf("AgeSignalsPlayBridge", StringComparison.Ordinal);
            var appleAt = interop.IndexOf("AgeSignalsAppleBridge", StringComparison.Ordinal);
            Assert.DoesNotContain("csharpTemplate", interop[playAt..appleAt], StringComparison.Ordinal);
            Assert.Contains("csharpDesktopTemplate", interop, StringComparison.Ordinal);
            Assert.Contains("fake", interop, StringComparison.Ordinal);
            Assert.Contains("AgeSignalsPlayBridge.checkAgeSignals()", interop, StringComparison.Ordinal);
            var adapter = File.ReadAllText(Path.Combine(outDir, "Platforms", "Windows", "AgeSignalsMauiServiceAdapter.cs"));
            Assert.Contains("AgeSignals.Services.AgeSignalService", adapter, StringComparison.Ordinal);
            Assert.Contains("RequestAgeVerificationAsync", adapter, StringComparison.Ordinal);
            Assert.Contains("requestAgeRange", swift, StringComparison.Ordinal);
            Assert.Contains("CheckUserAgeConsentGroupAsync", csharp, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void Remigrate_emits_three_stop_card_gradient_and_scroll_bar_visibility_across_hosts()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-hero-chrome-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "maui");
        var outDir = Path.Combine(root, "out");
        Directory.CreateDirectory(mauiDir);
        File.WriteAllText(Path.Combine(mauiDir, "HeroApp.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net9.0</TargetFramework><UseMaui>true</UseMaui></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "MainPage.xaml"),
            """
            <?xml version="1.0" encoding="utf-8" ?>
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.MainPage">
                <VerticalStackLayout>
                    <Border StrokeThickness="0" StrokeShape="RoundRectangle 28">
                        <Border.Background>
                            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                                <GradientStop Color="#4521C2" Offset="0" />
                                <GradientStop Color="#6E3FF3" Offset="0.55" />
                                <GradientStop Color="#2563EB" Offset="1" />
                            </LinearGradientBrush>
                        </Border.Background>
                        <Label Text="Control Gallery" FontFamily="InterBold" FontSize="28" TextColor="White" />
                    </Border>
                    <ScrollView Orientation="Horizontal" HorizontalScrollBarVisibility="Never">
                        <HorizontalStackLayout>
                            <Label Text="All" />
                        </HorizontalStackLayout>
                    </ScrollView>
                </VerticalStackLayout>
            </ContentPage>
            """);

        try
        {
            var result = MauiMigrator.Migrate(mauiDir, outDir);
            Assert.True(result.GeneratedFiles.Count > 0);

            var sharedDir = Path.Combine(outDir, "Shared");
            var stSource = string.Join("\n", Directory.EnumerateFiles(sharedDir, "*.st").Select(File.ReadAllText));
            Assert.Contains("backgroundBrushStart: '#4521C2'", stSource, StringComparison.Ordinal);
            Assert.Contains("backgroundBrushMid: '#6E3FF3'", stSource, StringComparison.Ordinal);
            Assert.Contains("backgroundBrushEnd: '#2563EB'", stSource, StringComparison.Ordinal);
            Assert.Contains("horizontalScrollBarVisibility: #never", stSource, StringComparison.Ordinal);

            var cardSpec = St2Native.Core.Workspace.BuiltInClassCatalog.All.Single(c => c.Name == "Card");
            Assert.Contains(cardSpec.Methods, m => m.Selector == "backgroundBrushMid:");
            var scrollSpec = St2Native.Core.Workspace.BuiltInClassCatalog.All.Single(c => c.Name == "ScrollView");
            Assert.Contains(scrollSpec.Methods, m => m.Selector == "horizontalScrollBarVisibility:");
            Assert.Contains(scrollSpec.Methods, m => m.Selector == "verticalScrollBarVisibility:");

            var ws = new St2Native.Core.Workspace.SmalltalkWorkspace(outDir);
            ws.RebuildAllTargets();
            var genRoot = Path.Combine(outDir, "Generated");
            var desktopRt = Directory.EnumerateFiles(genRoot, "TalkDSLDesktopRuntime.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText).First();
            Assert.Contains("backgroundBrushMid", desktopRt, StringComparison.Ordinal);
            Assert.Contains("ResolveDesktopScrollBarVisibility", desktopRt, StringComparison.Ordinal);
            Assert.Contains("ResolveDesktopHorizontalAlignment(c, HorizontalAlignment.Stretch)", ws.EmitCSharpDesktopRuntime(), StringComparison.Ordinal);

            var kotlinRt = Directory.EnumerateFiles(genRoot, "ComposeWidgets.kt", SearchOption.AllDirectories)
                .Select(File.ReadAllText).First();
            Assert.Contains("backgroundBrushMid", kotlinRt, StringComparison.Ordinal);
            Assert.Contains("m = m.offset(x = ox.dp, y = oy.dp)", kotlinRt, StringComparison.Ordinal);
            Assert.Contains("l.coerceAtLeast(0f)", kotlinRt, StringComparison.Ordinal);

            var swiftRt = string.Join("\n",
                Directory.EnumerateFiles(Path.Combine(genRoot), "*.swift", SearchOption.AllDirectories)
                    .Where(p => p.Contains("SwiftIOS", StringComparison.Ordinal))
                    .Select(File.ReadAllText));
            Assert.Contains("backgroundBrushMid", swiftRt, StringComparison.Ordinal);
            Assert.Contains("horizontalScrollBarVisibility", swiftRt, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void BlazorWasmPublisher_rewrites_index_and_extracts_portable_services()
    {
        Assert.Equal("asset://blazor/index.html", MauiBlazorWasmPublisher.ResolveHostPageSource("wwwroot/index.html"));
        Assert.Equal("asset://blazor/app.html", MauiBlazorWasmPublisher.ResolveHostPageSource("/wwwroot/app.html"));

        var hybridHtml = """
            <!DOCTYPE html>
            <html><body><div id="app">Loading...</div>
            <script src="_framework/blazor.webview.js" autostart="false"></script>
            </body></html>
            """;
        var wasmHtml = MauiBlazorWasmPublisher.RewriteIndexHtmlForWasm(hybridHtml);
        Assert.Contains("_framework/blazor.webassembly.js", wasmHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("blazor.webview.js", wasmHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("autostart=\"false\"", wasmHtml, StringComparison.Ordinal);

        Assert.True(MauiBlazorWasmPublisher.IsPureDotNetSource("namespace Demo.Data; public class WeatherForecastService {}"));
        Assert.False(MauiBlazorWasmPublisher.IsPureDotNetSource("using Microsoft.Maui.Controls; public class Foo {}"));

        var mauiProgram = """
            builder.Services.AddMauiBlazorWebView();
            builder.Services.AddSingleton<WeatherForecastService>();
            builder.Services.AddScoped<UnknownMauiOnlyService>();
            """;
        var services = MauiBlazorWasmPublisher.ExtractPortableServiceRegistrations(
            mauiProgram,
            new HashSet<string>(StringComparer.Ordinal) { "WeatherForecastService" });
        Assert.Single(services);
        Assert.Equal("builder.Services.AddSingleton<WeatherForecastService>();", services[0]);
    }

    [Fact]
    public void CodeOnlyClassHierarchy_remigrate_emits_hierarchy_tree_and_theme_chrome()
    {
        var root = Path.Combine(Path.GetTempPath(), "st2native-classhierarchy-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "ClassHierarchy");
        var stylesDir = Path.Combine(mauiDir, "Resources", "Styles");
        var outDir = Path.Combine(root, "ClassHierarchy-TalkDSL");
        Directory.CreateDirectory(stylesDir);
        try
        {
            File.WriteAllText(Path.Combine(mauiDir, "ClassHierarchy.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <UseMaui>true</UseMaui>
                  </PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(stylesDir, "Colors.xaml"), """
                <?xml version="1.0" encoding="UTF-8" ?>
                <ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
                    <Color x:Key="PrimaryLight">#512BD4</Color>
                    <Color x:Key="PrimaryDark">#A893FF</Color>
                    <Color x:Key="BackgroundLight">#F6F5FA</Color>
                    <Color x:Key="BackgroundDark">#0F0E14</Color>
                    <Color x:Key="SurfaceLight">#FFFFFF</Color>
                    <Color x:Key="SurfaceDark">#1D1B27</Color>
                    <Color x:Key="OutlineLight">#E3E0EC</Color>
                    <Color x:Key="OutlineDark">#353146</Color>
                    <Color x:Key="TextPrimaryLight">#17151F</Color>
                    <Color x:Key="TextPrimaryDark">#F4F2FA</Color>
                    <Color x:Key="TextSecondaryLight">#5B5670</Color>
                    <Color x:Key="TextSecondaryDark">#ADA8BF</Color>
                </ResourceDictionary>
                """);
            File.WriteAllText(Path.Combine(mauiDir, "ClassHierarchyPage.cs"), """
                using System.Reflection;
                namespace ClassHierarchy;
                public class ClassHierarchyPage : ContentPage
                {
                    public ClassHierarchyPage()
                    {
                        var eyebrow = new Label { Text = ".NET MAUI · REFLECTION" };
                        var title = new Label { Text = "Class hierarchy" };
                        var lead = new Label { Text = "The public top-level types in Microsoft.Maui.Controls, each indented under its base class. Abstract and static classes, which you can't create, are highlighted." };
                        var assembly = typeof(View).GetTypeInfo().Assembly;
                        var types = assembly.ExportedTypes;
                        var root = new ClassAndSubclasses(typeof(Object), false);
                        AddItemToStackLayout(root, 0);
                    }
                    void AddItemToStackLayout(ClassAndSubclasses parentClass, int level) { }
                }
                """);

            var result = MauiMigrator.Migrate(mauiDir, outDir);
            Assert.True(result.GeneratedFiles.Count > 0);
            var appSt = File.ReadAllText(Path.Combine(outDir, "Shared", "ClassHierarchy.st"));
            Assert.DoesNotContain("Migrated MAUI App", appSt, StringComparison.Ordinal);
            Assert.Contains("SmalltalkMVUApp subclass: #ClassHierarchyApp", appSt, StringComparison.Ordinal);
            Assert.Contains("hierarchyEntries", appSt, StringComparison.Ordinal);
            Assert.Contains("typeListView: entries", appSt, StringComparison.Ordinal);
            Assert.Contains("inject: (VerticalStack new", appSt, StringComparison.Ordinal);
            Assert.Contains("WrapStack new", appSt, StringComparison.Ordinal);
            Assert.Contains("{AppThemeBinding Light=#512BD4, Dark=#A893FF}", appSt, StringComparison.Ordinal);
            Assert.Contains("#('System.Object' 0 false)", appSt, StringComparison.Ordinal);
            Assert.Contains("#('BindableObject' 1 true)", appSt, StringComparison.Ordinal);

            // Evaluate in SmalltalkInterpreter (Live host path) and assert indented rows render.
            var ws = new St2Native.Core.Workspace.SmalltalkWorkspace(outDir);
            ws.Reload();
            var interp = ws.Interpreter;
            var app = interp.Evaluate("ClassHierarchyApp new");
            var model = interp.SendMessage(app, "init");
            var view = Assert.IsType<St2Native.Core.Interpreter.StWidgetNode>(
                interp.SendMessage(app, "view:dispatch:", model, interp.Evaluate("[ :msg | msg ]")));
            Assert.Equal("VerticalStack", view.Kind);
            Assert.Equal(true, view.Props["equalChildren"]);

            // Verify native targets (including C# Desktop with inject:into:) emit cleanly.
            ws.RebuildAllTargets();
            var genRoot = Path.Combine(outDir, "Generated");
            var csFiles = Directory.EnumerateFiles(genRoot, "*.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText)
                .ToList();
            Assert.Contains(csFiles, src => src.Contains("TalkDSLRuntime.InjectInto", StringComparison.Ordinal));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }
}
