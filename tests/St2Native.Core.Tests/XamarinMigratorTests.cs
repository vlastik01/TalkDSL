using System.Diagnostics;
using St2Native.Core.Migration.Xamarin;
using Xunit;

namespace St2Native.Core.Tests;

public sealed class XamarinMigratorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xamarin-migrator-" + Guid.NewGuid().ToString("N"));
    private readonly string _source;

    public XamarinMigratorTests()
    {
        _source = Path.Combine(_root, "src");
        XamarinFixture.WriteTo(_source);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private XamarinMigrationResult Migrate(XamarinProjectLayout layout = XamarinProjectLayout.SingleProject, string outName = "out") =>
        XamarinMigrator.Migrate(_source, Path.Combine(_root, outName), new XamarinMigrationOptions(layout));

    private static string SharedOut(XamarinMigrationResult r) => Path.Combine(r.OutputDirectory, XamarinFixture.AppName);

    private string Src(string relative) => Path.Combine(_source, relative);

    private static string[] NonUsingLines(string text) =>
        text.Replace("\r\n", "\n").Split('\n').Where(l => !l.TrimStart().StartsWith("using ", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void Scanner_classifies_shared_heads_and_other_projects()
    {
        var projects = XamarinProjectScanner.Scan(_source);
        Assert.Equal(XamarinProjectKind.Shared, projects.Single(p => p.Name == "Contoso.Notes").Kind);
        Assert.Equal(XamarinProjectKind.Android, projects.Single(p => p.Name == "Contoso.Notes.Android").Kind);
        Assert.Equal(XamarinProjectKind.iOS, projects.Single(p => p.Name == "Contoso.Notes.iOS").Kind);
        Assert.Equal(XamarinProjectKind.Other, projects.Single(p => p.Name == "Contoso.Notes.UITests").Kind);
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void ViewModels_are_unchanged_except_usings(XamarinProjectLayout layout)
    {
        var r = Migrate(layout);
        foreach (var rel in new[] { "ViewModels/BaseViewModel.cs", "ViewModels/MainViewModel.cs", "Services/IGreetingService.cs", "Models/Note.cs" })
        {
            var before = File.ReadAllText(Src(Path.Combine(XamarinFixture.AppName, rel)));
            var after = File.ReadAllText(Path.Combine(SharedOut(r), rel));
            Assert.Equal(NonUsingLines(before), NonUsingLines(after));
        }

        var vm = File.ReadAllText(Path.Combine(SharedOut(r), "ViewModels/MainViewModel.cs"));
        Assert.Contains("using Microsoft.Maui.Controls;", vm);
        Assert.Contains("using Microsoft.Maui.Storage;", vm);
        Assert.DoesNotContain("Xamarin", vm);
    }

    [Fact]
    public void Untouched_files_are_copied_byte_for_byte()
    {
        var r = Migrate();
        var shared = SharedOut(r);
        Assert.Equal(File.ReadAllBytes(Src("Contoso.Notes/Models/Note.cs")), File.ReadAllBytes(Path.Combine(shared, "Models/Note.cs")));
        Assert.Equal(File.ReadAllBytes(Src("Contoso.Notes/Fonts/OpenSans-Regular.ttf")), File.ReadAllBytes(Path.Combine(shared, "Fonts/OpenSans-Regular.ttf")));
        Assert.Equal(File.ReadAllBytes(Src("Contoso.Notes.Android/Resources/mipmap-hdpi/icon.png")),
            File.ReadAllBytes(Path.Combine(shared, "Platforms/Android/Resources/mipmap-hdpi/icon.png")));
        Assert.Contains(r.Files, f => f.Action == MigrationFileAction.Copied && f.SourcePath == "Contoso.Notes/Models/Note.cs");
    }

    [Fact]
    public void Source_folder_is_never_modified()
    {
        var before = Snapshot(_source);
        Migrate();
        Migrate(XamarinProjectLayout.MultiProject, "out-multi");
        Assert.Equal(before, Snapshot(_source));
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void Xaml_uses_maui_namespace(XamarinProjectLayout layout)
    {
        var r = Migrate(layout);
        foreach (var xaml in Directory.EnumerateFiles(r.OutputDirectory, "*.xaml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(xaml);
            Assert.Contains("xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\"", text);
            Assert.DoesNotContain("xamarin.com/schemas", text);
        }
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void CSharp_has_no_Xamarin_Forms_references(XamarinProjectLayout layout)
    {
        var r = Migrate(layout);
        var excluded = r.Files.Where(f => f.Action == MigrationFileAction.ExcludedFromBuild)
            .Select(f => Path.GetFullPath(Path.Combine(r.OutputDirectory, f.OutputPath)))
            .ToHashSet();
        Assert.NotEmpty(excluded);
        foreach (var cs in Directory.EnumerateFiles(r.OutputDirectory, "*.cs", SearchOption.AllDirectories))
        {
            if (excluded.Contains(Path.GetFullPath(cs)))
                continue;
            var text = File.ReadAllText(cs);
            Assert.False(text.Contains("Xamarin.Forms", StringComparison.Ordinal), $"{cs} still references Xamarin.Forms");
            Assert.False(text.Contains("Xamarin.Essentials", StringComparison.Ordinal), $"{cs} still references Xamarin.Essentials");
        }
    }

    [Fact]
    public void Head_startup_is_converted()
    {
        var r = Migrate();
        var activity = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/Android/MainActivity.cs"));
        Assert.Contains("MauiAppCompatActivity", activity);
        Assert.DoesNotContain("Forms.Init", activity);
        Assert.DoesNotContain("LoadApplication", activity);
        Assert.DoesNotContain("TabLayoutResource", activity);
        Assert.Contains("Platform.Init(this, savedInstanceState);", activity);
        Assert.Contains("Theme = \"@style/MainTheme\"", activity);

        var appDelegate = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/iOS/AppDelegate.cs"));
        Assert.Contains("MauiUIApplicationDelegate", appDelegate);
        Assert.Contains("protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();", appDelegate);
        Assert.DoesNotContain("LoadApplication", appDelegate);

        var mainApp = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/Android/MainApplication.cs"));
        Assert.Contains("namespace Contoso.Notes.Droid", mainApp);
        Assert.Contains("MauiApplication", mainApp);

        Assert.True(File.Exists(Path.Combine(SharedOut(r), "Platforms/Android/AndroidManifest.xml")));
        Assert.False(File.Exists(Path.Combine(SharedOut(r), "Platforms/Android/Resources/layout/Tabbar.axml")));
        Assert.False(File.Exists(Path.Combine(SharedOut(r), "Platforms/Android/Resources/Resource.designer.cs")));

        var plist = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/iOS/Info.plist"));
        Assert.Contains("<string>15.0</string>", plist);
        Assert.Contains("<key>UIApplicationSceneManifest</key>", plist);
        var sceneDelegate = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/iOS/SceneDelegate.cs"));
        Assert.Contains("namespace Contoso.Notes.iOS", sceneDelegate);
        Assert.Contains("MauiUISceneDelegate", sceneDelegate);

        var manifest = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/Android/AndroidManifest.xml"));
        Assert.Contains("android:minSdkVersion=\"24\"", manifest);
        Assert.DoesNotContain("targetSdkVersion", manifest);
        Assert.DoesNotContain("package=", manifest);
        Assert.Contains("android:versionName=\"1.2\">", manifest);
        Assert.Contains("<ApplicationId>com.contoso.notes</ApplicationId>", File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj")));

        var assemblyInfo = File.ReadAllText(Path.Combine(SharedOut(r), "Platforms/Android/Properties/AssemblyInfo.cs"));
        Assert.DoesNotContain("AssemblyTitle", assemblyInfo);
        Assert.Contains("UsesPermission", assemblyInfo);
    }

    [Fact]
    public void Known_apis_are_rewritten_and_obsolete_ones_reported()
    {
        var r = Migrate();
        var page = File.ReadAllText(Path.Combine(SharedOut(r), "MainPage.xaml.cs"));
        Assert.Contains("BackgroundColor = Colors.White;", page);
        Assert.Contains("using Microsoft.Maui.Graphics;", page);
        Assert.Contains("Device.BeginInvokeOnMainThread", page);

        var obsolete = r.Gaps.Single(g => g.Subject == "ObsoleteApis");
        Assert.Contains("MainPage.xaml.cs", obsolete.WhatToDo);
    }

    [Fact]
    public void Obsolete_maui_apis_in_the_fixture_are_listed_in_the_modernize_gap()
    {
        var r = Migrate();
        var whatToDo = r.Gaps.Single(g => g.Subject == "ObsoleteApis").WhatToDo;
        Assert.Contains("`Contoso.Notes/App.xaml.cs` line 5: `[XamlCompilation]`", whatToDo);
        Assert.Contains("`Contoso.Notes/App.xaml.cs` line 16: Setting `Application.MainPage`", whatToDo);
        Assert.Contains("`Contoso.Notes/MainPage.xaml` line 10: `<ListView>`", whatToDo);
        Assert.Contains("`Contoso.Notes/MainPage.xaml` line 13: `<TextCell>`", whatToDo);
        Assert.Contains("`Contoso.Notes/MainPage.xaml.cs` line 19: `Device.BeginInvokeOnMainThread`", whatToDo);
        Assert.Single(whatToDo.Split('\n'), l => l.Contains("<ListView>"));

        var app = File.ReadAllText(Path.Combine(SharedOut(r), "App.xaml.cs"));
        Assert.Contains("MainPage = new NavigationPage(new MainPage());", app);
    }

    [Fact]
    public void CSharp_rewriter_reports_obsolete_maui_apis_without_changing_them()
    {
        const string source = """
using Xamarin.Forms;

namespace Demo
{
    public class DetailsPage : ContentPage
    {
        public Page MainPage { get; set; }

        public async void OnTapped()
        {
            await DisplayAlert("Hi", "There", "OK");
            await this.FadeTo(0.5, 250);
            Content = new Frame { HorizontalOptions = LayoutOptions.FillAndExpand };
            MainPage = null;
        }
    }
}
""";
        var report = XamarinCSharpRewriter.Rewrite(source, new XamarinCSharpContext(XamarinProjectKind.Shared, "Demo", new Dictionary<string, string>()));
        var messages = report.ObsoleteApis.Select(o => o.Message).ToList();
        Assert.Contains(messages, m => m.StartsWith("`DisplayAlert`") && m.Contains("DisplayAlertAsync"));
        Assert.Contains(messages, m => m.StartsWith("`FadeTo`") && m.Contains("FadeToAsync"));
        Assert.Contains(messages, m => m.StartsWith("`Frame`") && m.Contains("Border"));
        Assert.Contains(messages, m => m.StartsWith("`LayoutOptions.FillAndExpand`"));
        Assert.DoesNotContain(messages, m => m.Contains("Application.MainPage"));
        Assert.Equal(4, messages.Count);
        Assert.Contains("await DisplayAlert(\"Hi\", \"There\", \"OK\");", report.NewText);
    }

    [Fact]
    public void DependencyService_registrations_move_to_MauiProgram()
    {
        var single = Migrate();
        var program = File.ReadAllText(Path.Combine(SharedOut(single), "MauiProgram.cs"));
        Assert.Contains("builder.UseMauiApp<global::Contoso.Notes.App>();", program);
        Assert.Contains("#if ANDROID", program);
        Assert.Contains("builder.Services.AddSingleton<global::Contoso.Notes.Services.IGreetingService, global::Contoso.Notes.Droid.GreetingService>();", program);
        Assert.Contains("#if IOS", program);
        Assert.Contains("builder.Services.AddSingleton<global::Contoso.Notes.Services.IGreetingService, global::Contoso.Notes.iOS.GreetingService>();", program);

        var service = File.ReadAllText(Path.Combine(SharedOut(single), "Platforms/iOS/Services/GreetingService.cs"));
        Assert.Contains("[assembly: Dependency(typeof(Contoso.Notes.iOS.GreetingService))]", service);
        Assert.Contains(single.Gaps, g => g.Subject == "DependencyService");

        var multi = Migrate(XamarinProjectLayout.MultiProject, "out-multi");
        var multiProgram = File.ReadAllText(Path.Combine(SharedOut(multi), "MauiProgram.cs"));
        Assert.DoesNotContain("AddSingleton", multiProgram);
        var mainApp = File.ReadAllText(Path.Combine(multi.OutputDirectory, "Contoso.Notes.Android/MainApplication.cs"));
        Assert.Contains("builder.Services.AddSingleton<global::Contoso.Notes.Services.IGreetingService, global::Contoso.Notes.Droid.GreetingService>();", mainApp);
        var appDelegate = File.ReadAllText(Path.Combine(multi.OutputDirectory, "Contoso.Notes.iOS/AppDelegate.cs"));
        Assert.Contains("global::Contoso.Notes.iOS.GreetingService", appDelegate);
        Assert.Contains("using Microsoft.Extensions.DependencyInjection;", appDelegate);
    }

    [Fact]
    public void Custom_renderer_is_copied_excluded_from_build_and_reported()
    {
        var r = Migrate();
        var renderer = Path.Combine(SharedOut(r), "Platforms/Android/Renderers/RoundedEntryRenderer.cs");
        Assert.Equal(File.ReadAllBytes(Src("Contoso.Notes.Android/Renderers/RoundedEntryRenderer.cs")), File.ReadAllBytes(renderer));
        Assert.Contains(r.Files, f => f.Action == MigrationFileAction.ExcludedFromBuild && f.SourcePath!.EndsWith("RoundedEntryRenderer.cs"));

        var csproj = File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj"));
        Assert.Contains("<Compile Remove=\"Platforms\\Android\\Renderers\\RoundedEntryRenderer.cs\" />", csproj);
        Assert.Contains(r.Gaps, g => g.Category == "Renderer" && g.Subject == "RoundedEntryRenderer");
        Assert.True(File.Exists(Path.Combine(r.GapsDirectory, "Renderer_RoundedEntryRenderer.md")));
    }

    [Fact]
    public void SingleProject_layout()
    {
        var r = Migrate();
        var csproj = File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj"));
        Assert.Contains("<TargetFrameworks>net11.0-android;net11.0-ios</TargetFrameworks>", csproj);
        Assert.Contains("<SingleProject>true</SingleProject>", csproj);
        Assert.Contains("<ApplicationId>com.contoso.notes</ApplicationId>", csproj);
        Assert.Contains("<ApplicationTitle>Contoso Notes</ApplicationTitle>", csproj);
        Assert.Contains("<ApplicationDisplayVersion>1.2</ApplicationDisplayVersion>", csproj);
        Assert.Contains("<ApplicationVersion>3</ApplicationVersion>", csproj);
        Assert.Contains("Microsoft.Maui.Controls", csproj);
        Assert.Contains("Newtonsoft.Json", csproj);
        Assert.DoesNotContain("Include=\"Xamarin", csproj);
        Assert.Contains("<EmbeddedResource Include=\"Fonts\\OpenSans-Regular.ttf\" />", csproj);

        Assert.Single(Directory.EnumerateFiles(r.OutputDirectory, "*.csproj", SearchOption.AllDirectories));
        Assert.Equal("<Solution>\n  <Project Path=\"Contoso.Notes/Contoso.Notes.csproj\" />\n</Solution>\n",
            File.ReadAllText(r.SolutionPath).Replace("\r\n", "\n"));
    }

    [Fact]
    public void MultiProject_layout()
    {
        var r = Migrate(XamarinProjectLayout.MultiProject);
        var lib = File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj"));
        Assert.DoesNotContain("<SingleProject>", lib);
        Assert.DoesNotContain("<OutputType>Exe</OutputType>", lib);

        var android = File.ReadAllText(Path.Combine(r.OutputDirectory, "Contoso.Notes.Android/Contoso.Notes.Android.csproj"));
        Assert.Contains("<TargetFramework>net11.0-android</TargetFramework>", android);
        Assert.Contains("<ProjectReference Include=\"..\\Contoso.Notes\\Contoso.Notes.csproj\" />", android);
        Assert.Contains("<AndroidManifest>Properties\\AndroidManifest.xml</AndroidManifest>", android);
        Assert.Contains("<RootNamespace>Contoso.Notes.Droid</RootNamespace>", android);

        var ios = File.ReadAllText(Path.Combine(r.OutputDirectory, "Contoso.Notes.iOS/Contoso.Notes.iOS.csproj"));
        Assert.Contains("<TargetFramework>net11.0-ios</TargetFramework>", ios);

        Assert.True(File.Exists(Path.Combine(r.OutputDirectory, "Contoso.Notes.Android/MainActivity.cs")));
        Assert.True(File.Exists(Path.Combine(r.OutputDirectory, "Contoso.Notes.iOS/AppDelegate.cs")));
        Assert.False(Directory.Exists(Path.Combine(SharedOut(r), "Platforms")));

        var slnx = File.ReadAllText(r.SolutionPath);
        Assert.Contains("Contoso.Notes.Android/Contoso.Notes.Android.csproj", slnx);
        Assert.Contains("Contoso.Notes.iOS/Contoso.Notes.iOS.csproj", slnx);
    }

    private void AddProject(string name, string csproj, params (string File, string Content)[] files)
    {
        var dir = Src(name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, name + ".csproj"), csproj);
        foreach (var (file, content) in files)
            File.WriteAllText(Path.Combine(dir, file), content);
    }

    private const string LegacyIosProject = """
<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <ProjectTypeGuids>{0};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Xamarin.Forms" Version="5.0.0.2612" />
    {1}
  </ItemGroup>
  <Import Project="$(MSBuildExtensionsPath)\Xamarin\iOS\Xamarin.iOS.CSharp.targets" />
</Project>
""";

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void Heads_skip_test_runners_and_app_extensions_and_libraries_are_copied(XamarinProjectLayout layout)
    {
        AddProject("Contoso.Notes.Core", """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
  </PropertyGroup>
</Project>
""", ("Clock.cs", "namespace Contoso.Notes.Core { public static class Clock { } }"));
        var sharedProject = Src("Contoso.Notes/Contoso.Notes.csproj");
        File.WriteAllText(sharedProject, File.ReadAllText(sharedProject).Replace("</Project>",
            "  <ItemGroup>\n    <ProjectReference Include=\"..\\Contoso.Notes.Core\\Contoso.Notes.Core.csproj\" />\n  </ItemGroup>\n</Project>"));
        AddProject("Contoso.Notes.iOS.Extension",
            LegacyIosProject.Replace("{0}", "{EE2C853D-36AF-4FDB-B1AD-8E90477E2198}").Replace("{1}", ""));
        AddProject("Contoso.Notes.A.TestRunner.iOS",
            LegacyIosProject.Replace("{0}", "{FEACFBD2-3405-455C-9665-78FE426C6842}").Replace("{1}", "<PackageReference Include=\"xunit\" Version=\"2.4.1\" />"),
            ("AppDelegate.cs", "class AppDelegate { void Go() { LoadApplication(null); } }"));

        var r = Migrate(layout);

        var iosEntries = r.Files.Where(f => f.SourcePath?.Contains(".iOS", StringComparison.Ordinal) == true).ToList();
        Assert.NotEmpty(iosEntries);
        Assert.All(iosEntries, f => Assert.StartsWith("Contoso.Notes.iOS/", f.SourcePath));
        Assert.Contains(r.Gaps, g => g.Category == "Project" && g.Subject == "Contoso.Notes.A.TestRunner.iOS" && g.Message.StartsWith("Test project"));
        Assert.Contains(r.Gaps, g => g.Category == "Project" && g.Subject == "Contoso.Notes.iOS.Extension" && g.Message.StartsWith("iOS app extension"));
        Assert.DoesNotContain(r.Gaps, g => g.Subject == "Contoso.Notes.Core");

        Assert.True(File.Exists(Path.Combine(r.OutputDirectory, "Contoso.Notes.Core/Clock.cs")));
        Assert.Equal(File.ReadAllBytes(Src("Contoso.Notes.Core/Contoso.Notes.Core.csproj")),
            File.ReadAllBytes(Path.Combine(r.OutputDirectory, "Contoso.Notes.Core/Contoso.Notes.Core.csproj")));
        Assert.Contains("Contoso.Notes.Core/Contoso.Notes.Core.csproj", File.ReadAllText(r.SolutionPath));
        Assert.Contains("<ProjectReference Include=\"..\\Contoso.Notes.Core\\Contoso.Notes.Core.csproj\" />",
            File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj")));
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void Renderers_on_bases_maui_still_ships_are_kept_and_registered(XamarinProjectLayout layout)
    {
        File.WriteAllText(Src("Contoso.Notes/PressableView.cs"),
            "using Xamarin.Forms;\n\nnamespace Contoso.Notes.Controls\n{\n    public class PressableView : ContentView { }\n}\n");
        File.WriteAllText(Src("Contoso.Notes.Android/PressableViewRenderer.cs"), """
using Android.Content;
using Xamarin.Forms;
using Xamarin.Forms.Platform.Android;
using Contoso.Notes.Controls;
using Contoso.Notes.Droid;

[assembly: ExportRenderer(typeof(PressableView), typeof(PressableViewRenderer))]
namespace Contoso.Notes.Droid
{
    public class PressableViewRenderer : VisualElementRenderer<PressableView>
    {
        public PressableViewRenderer(Context context) : base(context) { }
    }
}
""");
        File.WriteAllText(Src("Contoso.Notes.iOS/PressableViewRenderer.cs"), """
using Xamarin.Forms;
using Xamarin.Forms.Platform.iOS;
using Contoso.Notes.Controls;

[assembly: ExportRenderer(typeof(PressableView), typeof(Contoso.Notes.iOS.PressableViewRenderer))]
namespace Contoso.Notes.iOS
{
    public class PressableViewRenderer : VisualElementRenderer<PressableView> { }
}
""");

        var r = Migrate(layout);

        var android = r.Files.Single(f => f.SourcePath == "Contoso.Notes.Android/PressableViewRenderer.cs");
        Assert.Equal(MigrationFileAction.Converted, android.Action);
        var text = File.ReadAllText(Path.Combine(r.OutputDirectory, android.OutputPath));
        Assert.DoesNotContain("ExportRenderer", text);
        Assert.DoesNotContain("Xamarin", text);
        Assert.Contains("using Microsoft.Maui.Controls.Handlers.Compatibility;", text);
        Assert.Contains("public class PressableViewRenderer : VisualElementRenderer<PressableView>", text);
        Assert.Equal(MigrationFileAction.Converted, r.Files.Single(f => f.SourcePath == "Contoso.Notes.iOS/PressableViewRenderer.cs").Action);
        Assert.DoesNotContain(r.Gaps, g => g.Subject == "PressableViewRenderer");
        Assert.Contains(r.Gaps, g => g.Subject == "CompatibilityRenderers");
        Assert.Contains(r.Gaps, g => g.Subject == "RoundedEntryRenderer");

        var androidRegistration = "builder.ConfigureMauiHandlers(handlers => handlers.AddHandler(typeof(global::Contoso.Notes.Controls.PressableView), typeof(global::Contoso.Notes.Droid.PressableViewRenderer)));";
        var iosRegistration = "builder.ConfigureMauiHandlers(handlers => handlers.AddHandler(typeof(global::Contoso.Notes.Controls.PressableView), typeof(global::Contoso.Notes.iOS.PressableViewRenderer)));";
        var startup = string.Join("\n", Directory.GetFiles(r.OutputDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is "MauiProgram.cs" or "MainApplication.cs" or "AppDelegate.cs")
            .Select(File.ReadAllText));
        Assert.Contains(androidRegistration, startup);
        Assert.Contains(iosRegistration, startup);
        if (layout == XamarinProjectLayout.SingleProject)
        {
            var program = File.ReadAllText(Path.Combine(SharedOut(r), "MauiProgram.cs"));
            var androidBlock = program.IndexOf("#if ANDROID", StringComparison.Ordinal);
            Assert.InRange(program.IndexOf(androidRegistration, StringComparison.Ordinal), androidBlock + 1,
                program.IndexOf("#endif", androidBlock, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Packages_config_facades_and_orphaned_dependencies_are_not_carried_over()
    {
        var android = Src("Contoso.Notes.Android/Contoso.Notes.Android.csproj");
        File.WriteAllText(android, File.ReadAllText(android).Replace("</Project>", """
  <ItemGroup>
    <PackageReference Include="System.Collections" Version="4.3.0" />
    <PackageReference Include="Microsoft.Bcl.Build" Version="1.0.21" />
    <PackageReference Include="Acr.UserDialogs" Version="7.1.0.514" />
    <PackageReference Include="AndHUD" Version="1.4.3" />
    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
    <PackageReference Include="System.Reactive" Version="5.0.0" />
  </ItemGroup>
</Project>
"""));

        var r = Migrate();

        var csproj = File.ReadAllText(Path.Combine(SharedOut(r), "Contoso.Notes.csproj"));
        foreach (var dropped in new[] { "System.Collections", "Microsoft.Bcl.Build", "Acr.UserDialogs", "AndHUD" })
            Assert.DoesNotContain($"\"{dropped}\"", csproj);
        Assert.Contains("\"System.Reactive\"", csproj);
        Assert.Equal(1, csproj.Split("\"Newtonsoft.Json\"").Length - 1);
        Assert.Single(r.Gaps, g => g.Category == "Package" && g.Subject == "Acr.UserDialogs");
        Assert.DoesNotContain(r.Gaps, g => g.Subject == "AndHUD");
    }

    [Fact]
    public void Gaps_are_written_for_packages_and_unmigrated_projects()
    {
        var r = Migrate();
        Assert.Contains(r.Gaps, g => g.Category == "Package" && g.Subject == "Xamarin.CommunityToolkit");
        Assert.Contains(r.Gaps, g => g.Category == "Project" && g.Subject == "Contoso.Notes.UITests");
        Assert.DoesNotContain(r.Gaps, g => g.Subject == "VerifyPackages");
        Assert.Equal(r.Gaps.Count, Directory.GetFiles(r.GapsDirectory, "*.md").Length);

        foreach (var gapFile in r.GapFiles)
        {
            var md = File.ReadAllText(gapFile);
            Assert.Contains("- **Status:** Open", md);
            Assert.Contains("## What to do", md);
            Assert.Contains("## Agent prompt", md);
            Assert.False(St2Native.Core.Migration.Maui.MauiResolvedGapStore.IsResolvedMarkdown(md));
        }
    }

    [Fact]
    public void Migration_is_deterministic()
    {
        foreach (var layout in new[] { XamarinProjectLayout.SingleProject, XamarinProjectLayout.MultiProject })
        {
            var a = Migrate(layout, "det-a-" + layout);
            var b = Migrate(layout, "det-b-" + layout);
            Assert.Equal(Snapshot(a.OutputDirectory), Snapshot(b.OutputDirectory));

            var again = Migrate(layout, "det-a-" + layout);
            Assert.Equal(Snapshot(a.OutputDirectory), Snapshot(again.OutputDirectory));
        }
    }

    [Fact]
    public void Output_keeps_reflection_based_code()
    {
        var r = Migrate();
        var baseVm = File.ReadAllText(Path.Combine(SharedOut(r), "ViewModels/BaseViewModel.cs"));
        Assert.Contains("GetType().GetProperty(propertyName)", baseVm);
        var vm = File.ReadAllText(Path.Combine(SharedOut(r), "ViewModels/MainViewModel.cs"));
        Assert.Contains("DependencyService.Get<IGreetingService>()", vm);
        Assert.DoesNotContain(Directory.EnumerateDirectories(r.OutputDirectory, "*", SearchOption.AllDirectories),
            d => Path.GetFileName(d) == "Generated");
        foreach (var csproj in Directory.EnumerateFiles(r.OutputDirectory, "*.csproj", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(csproj);
            Assert.DoesNotContain("PublishAot", text);
            Assert.DoesNotContain("IsAotCompatible", text);
        }
    }

    [Fact]
    public void Refuses_unsafe_output_folders()
    {
        Assert.Throws<InvalidOperationException>(() => XamarinMigrator.Migrate(_source, Path.Combine(_source, "out")));

        var foreign = Path.Combine(_root, "foreign", XamarinFixture.AppName + ".Maui");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "keep.txt"), "user data");
        Assert.Throws<InvalidOperationException>(() => XamarinMigrator.Migrate(_source, Path.Combine(_root, "foreign")));
        Assert.True(File.Exists(Path.Combine(foreign, "keep.txt")));
    }

    [Fact]
    public void Xaml_rewriter_reports_layouts_without_a_direct_replacement()
    {
        var (text, gaps) = XamarinXamlRewriter.Rewrite("""
<ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
             xmlns:xct="http://xamarin.com/schemas/2020/toolkit">
    <RelativeLayout />
</ContentPage>
""");
        Assert.NotNull(text);
        Assert.Contains("http://schemas.microsoft.com/dotnet/2021/maui", text);
        Assert.Equal(2, gaps.Count);
    }

    [Fact]
    public void Xaml_scan_reports_obsolete_controls_once_per_element()
    {
        var found = XamarinXamlRewriter.FindObsoleteApis("""
<StackLayout>
    <Frame Padding="8">
        <Label Text="Hi" HorizontalOptions="CenterAndExpand" />
    </Frame>
    <ListView>
        <ListView.ItemTemplate>
            <DataTemplate><ViewCell /></DataTemplate>
        </ListView.ItemTemplate>
    </ListView>
    <CollectionView />
</StackLayout>
""");
        Assert.Equal(
            [(2, "`<Frame>`"), (3, "`CenterAndExpand`"), (5, "`<ListView>`"), (7, "`<ViewCell>`")],
            found.Select(f => (f.Line, f.Message[..f.Message.IndexOf(" still", StringComparison.Ordinal)])).ToList());
    }

    [Fact]
    public void Xaml_rewrite_renames_properties_removed_in_maui()
    {
        var (text, _) = XamarinXamlRewriter.Rewrite("""
<TabbedPage xmlns="http://xamarin.com/schemas/2014/forms" xmlns:views="clr-namespace:Demo.Views" Icon="tabs.png">
    <TabbedPage.Resources>
        <Style x:Key="Round" TargetType="Button">
            <Setter Property="BorderRadius" Value="8" />
        </Style>
        <Style x:Key="Card" TargetType="views:Card">
            <Setter Property="BorderRadius" Value="8" />
        </Style>
        <Style TargetType="{x:Type Button}">
            <Setter Property="BorderRadius" Value="2" />
        </Style>
    </TabbedPage.Resources>
    <TabbedPage.ToolbarItems>
        <ToolbarItem Text="Add" Icon="add.png" />
        <ToolbarItem Text="Settings"><ToolbarItem.Icon>gear.png</ToolbarItem.Icon></ToolbarItem>
    </TabbedPage.ToolbarItems>
    <views:IconButton><views:IconButton.Icon>x.png</views:IconButton.Icon></views:IconButton>
    <views:CatalogView
        Title="Catalog"
        Icon="catalog.png" />
    <views:IconButton Icon="star.png" BorderRadius="4" />
    <Button Text="Go" BorderRadius="4" />
</TabbedPage>
""", new HashSet<string> { "CatalogView" });

        Assert.NotNull(text);
        Assert.Contains("TabbedPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\" xmlns:views=\"clr-namespace:Demo.Views\" IconImageSource=\"tabs.png\"", text);
        Assert.Contains("<Setter Property=\"CornerRadius\" Value=\"8\" />\n        </Style>\n        <Style x:Key=\"Card\"", text);
        Assert.Contains("<Style x:Key=\"Card\" TargetType=\"views:Card\">\n            <Setter Property=\"BorderRadius\"", text);
        Assert.Contains("<ToolbarItem Text=\"Add\" IconImageSource=\"add.png\" />", text);
        Assert.Contains("<Style TargetType=\"{x:Type Button}\">\n            <Setter Property=\"CornerRadius\" Value=\"2\" />", text);
        Assert.Contains("<ToolbarItem.IconImageSource>gear.png</ToolbarItem.IconImageSource>", text);
        Assert.Contains("<views:IconButton.Icon>x.png</views:IconButton.Icon>", text);
        Assert.Contains("Title=\"Catalog\"\n        IconImageSource=\"catalog.png\" />", text);
        Assert.Contains("<views:IconButton Icon=\"star.png\" BorderRadius=\"4\" />", text);
        Assert.Contains("<Button Text=\"Go\" CornerRadius=\"4\" />", text);
    }

    [Fact]
    public void Frames_inside_renderer_hosts_become_borders()
    {
        const string xaml = """
<Grid>
    <c:PressableView Pressed="OnPressed">
        <Frame CornerRadius="20"
               BackgroundColor="Transparent"
               IsClippedToBounds="true"
               Padding="0">
            <Label Text="Press Me" />
        </Frame>
    </c:PressableView>
    <c:PressableView>
        <Frame BorderColor="Red" HasShadow="True"><Frame.GestureRecognizers /></Frame>
    </c:PressableView>
    <c:PressableView><Frame x:Name="Named" /></c:PressableView>
    <Frame CornerRadius="3" />
</Grid>
""";
        var (text, replaced) = XamarinXamlRewriter.ReplaceFramesInside(xaml, ["PressableView"]);

        Assert.Equal(2, replaced);
        Assert.Equal(xaml.Split('\n').Length, text.Split('\n').Length);
        Assert.Contains("""
        <Border StrokeShape="RoundRectangle 20"
               BackgroundColor="Transparent"
               StrokeThickness="0"
               Padding="0">
            <Label Text="Press Me" />
        </Border>
""", text);
        Assert.Contains("<Border StrokeShape=\"RoundRectangle 5\" Padding=\"20\" Stroke=\"Red\"><Border.GestureRecognizers /></Border>", text);
        Assert.Contains("<c:PressableView><Frame x:Name=\"Named\" /></c:PressableView>", text);
        Assert.Contains("    <Frame CornerRadius=\"3\" />", text);
    }

    [Fact]
    public void Xaml_rewrite_fixes_nested_type_arguments_onplatform_elements_and_ios_shadows()
    {
        var (text, _) = XamarinXamlRewriter.Rewrite("""
<ResourceDictionary xmlns="http://xamarin.com/schemas/2014/forms" xmlns:ios="clr-namespace:Xamarin.Forms.PlatformConfiguration.iOSSpecific;assembly=Xamarin.Forms.Core">
  <OnPlatform x:Key="Brand"
    x:TypeArguments="x:String"
    Android="Brand.otf#Brand"
    iOS="Brand" />
  <OnPlatform x:Key="Gap" x:TypeArguments="x:Double" iOS="44"><On Platform="Android" Value="8" /></OnPlatform>
  <Thickness x:Key="Top" Top="{OnPlatform Android=8, iOS=44}" />
  <Style x:Key="Raised" TargetType="Button">
    <Setter Property="BackgroundColor" Value="White" />
    <Setter Property="ios:VisualElement.IsShadowEnabled">true</Setter>
    <Setter Property="ios:VisualElement.ShadowColor">Black</Setter>
    <Setter Property="ios:VisualElement.ShadowOffset" Value="10,10" />
    <Setter Property="ios:VisualElement.ShadowOpacity">0.2</Setter>
  </Style>
  <Style x:Key="Flat" TargetType="Button">
    <Setter Property="ios:VisualElement.ShadowColor">Black</Setter>
  </Style>
</ResourceDictionary>
""" + "\n<views:StatePage x:TypeArguments=\"local:HomeViewModel, local:HomeViewModel.State, x:String\" />\n");

        Assert.NotNull(text);
        Assert.Contains("""
  <OnPlatform x:Key="Brand"
    x:TypeArguments="x:String">
    <On Platform="Android" Value="Brand.otf#Brand" />
    <On Platform="iOS" Value="Brand" />
  </OnPlatform>
""", text);
        Assert.Contains("<OnPlatform x:Key=\"Gap\" x:TypeArguments=\"x:Double\">\n    <On Platform=\"iOS\" Value=\"44\" /><On Platform=\"Android\" Value=\"8\" /></OnPlatform>", text);
        Assert.Contains("Top=\"{OnPlatform Android=8, iOS=44}\"", text);
        Assert.Contains("""
    <Setter Property="BackgroundColor" Value="White" />
    <Setter Property="Shadow">
      <Shadow Brush="Black" Offset="10,10" Opacity="0.2" Radius="10" />
    </Setter>
  </Style>
""", text);
        Assert.Contains("<Setter Property=\"ios:VisualElement.ShadowColor\">Black</Setter>\n  </Style>\n</ResourceDictionary>", text);
        Assert.Contains("x:TypeArguments=\"local:HomeViewModel, local:HomeViewModel+State, x:String\"", text);
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void Linked_files_native_libraries_and_file_references_are_carried_over(XamarinProjectLayout layout)
    {
        WriteSource("Resources/Fonts/Brand.otf", [1, 2, 3]);
        WriteSource("Resources/Images/header.jpg", [4, 5]);
        WriteSource("Resources/AR/model.tflite", [6]);
        WriteSource("Contoso.Notes.Android/Libs/arm64-v8a/libnative.so", [7]);
        WriteSource("Contoso.Notes.iOS/Libs/libnative.a", [8]);
        WriteSource("Contoso.Notes.iOS/Entitlements.plist", "<plist><dict /></plist>\n");
        InsertIntoProject("Contoso.Notes.Android/Contoso.Notes.Android.csproj", """
  <ItemGroup>
    <Reference Include="Sharpnado.Presentation.Forms, Version=1.0.0.0">
      <HintPath>..\ThirdParties\Sharpnado\Sharpnado.Presentation.Forms.dll</HintPath>
    </Reference>
    <Reference Include="Newtonsoft.Json">
      <HintPath>..\packages\Newtonsoft.Json.12.0.2\lib\netstandard2.0\Newtonsoft.Json.dll</HintPath>
    </Reference>
    <AndroidNativeLibrary Include="Libs\arm64-v8a\libnative.so" />
    <AndroidAsset Include="..\Resources\Fonts\Brand.otf">
      <Link>Assets\Brand.otf</Link>
    </AndroidAsset>
    <AndroidResource Include="..\Resources\Images\header.jpg">
      <Link>Resources\drawable\header.jpg</Link>
    </AndroidResource>
  </ItemGroup>
""");
        InsertIntoProject("Contoso.Notes.iOS/Contoso.Notes.iOS.csproj", """
  <PropertyGroup>
    <MtouchExtraArgs>$(MtouchExtraArgs) -cxx -gcc_flags "-L${ProjectDir}/Libs/ -lnative -framework Foundation -framework Accelerate -force_load ${ProjectDir}/Libs/libnative.a"</MtouchExtraArgs>
  </PropertyGroup>
  <ItemGroup>
    <BundleResource Include="..\Resources\Fonts\Brand.otf">
      <Link>Resources\Fonts\Brand.otf</Link>
    </BundleResource>
    <BundleResource Include="..\Resources\AR\model.tflite">
      <Link>model.tflite</Link>
    </BundleResource>
  </ItemGroup>
""");

        var r = Migrate(layout);
        var single = layout == XamarinProjectLayout.SingleProject;
        var androidDir = single ? Path.Combine(SharedOut(r), "Platforms/Android") : Path.Combine(r.OutputDirectory, "Contoso.Notes.Android");
        var iosDir = single ? Path.Combine(SharedOut(r), "Platforms/iOS") : Path.Combine(r.OutputDirectory, "Contoso.Notes.iOS");
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(androidDir, "Assets/Brand.otf")));
        Assert.Equal([4, 5], File.ReadAllBytes(Path.Combine(androidDir, "Resources/drawable/header.jpg")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(iosDir, "Resources/Fonts/Brand.otf")));
        Assert.Equal([6], File.ReadAllBytes(Path.Combine(iosDir, "model.tflite")));
        Assert.False(File.Exists(Path.Combine(iosDir, "Entitlements.plist")));

        var androidProject = File.ReadAllText(single
            ? Path.Combine(SharedOut(r), "Contoso.Notes.csproj")
            : Path.Combine(androidDir, "Contoso.Notes.Android.csproj"));
        var iosProject = File.ReadAllText(single
            ? Path.Combine(SharedOut(r), "Contoso.Notes.csproj")
            : Path.Combine(iosDir, "Contoso.Notes.iOS.csproj"));
        var prefix = single ? "Platforms\\Android\\" : "";
        var iosPrefix = single ? "Platforms\\iOS\\" : "";
        Assert.Contains($"<AndroidNativeLibrary Include=\"{prefix}Libs\\arm64-v8a\\libnative.so\" />", androidProject);
        Assert.Contains($"""
    <NativeReference Include="{iosPrefix}Libs\libnative.a">
      <Kind>Static</Kind>
      <IsCxx>True</IsCxx>
      <ForceLoad>True</ForceLoad>
      <Frameworks>Foundation Accelerate</Frameworks>
    </NativeReference>
""", iosProject);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(iosProject, "<NativeReference "));
        Assert.Contains($"<BundleResource Include=\"{iosPrefix}model.tflite\" LogicalName=\"model.tflite\" />", iosProject);
        Assert.DoesNotContain("Brand.otf", androidProject + iosProject);

        var gap = Assert.Single(r.Gaps, g => g.Category == "Reference");
        Assert.Contains("`Sharpnado.Presentation.Forms` (`../ThirdParties/Sharpnado/Sharpnado.Presentation.Forms.dll`)", gap.WhatToDo);
        Assert.DoesNotContain("Newtonsoft", gap.WhatToDo);
    }

    [Fact]
    public void Android_application_class_themes_and_manifest_are_made_maui_ready()
    {
        File.WriteAllText(Src("Contoso.Notes.Android/MainApplication.cs"), """
using System;
using Android.App;
using Android.Runtime;

namespace Contoso.Notes.Droid
{
    [Application(Debuggable = true)]
    public class MainApplication : Application
    {
        public MainApplication(IntPtr handle, JniHandleOwnership transfer)
            : base(handle, transfer)
        {
        }
    }
}
""");
        var manifestPath = Src("Contoso.Notes.Android/Properties/AndroidManifest.xml");
        File.WriteAllText(manifestPath, File.ReadAllText(manifestPath).Replace("</application>",
            "<provider android:name=\"android.support.v4.content.FileProvider\" android:authorities=\"${applicationId}.fileprovider\" /></application>"));
        File.WriteAllText(Src("Contoso.Notes.Android/Resources/values/dialogs.xml"),
            "<resources>\n    <style name=\"Dialog\" parent=\"Theme.AppCompat.Light.Dialog\" />\n    <style name=\"Bare\" parent=\"@style/Theme.AppCompat.NoActionBar\" />\n</resources>\n");

        var r = Migrate();
        var android = Path.Combine(SharedOut(r), "Platforms/Android");
        var app = File.ReadAllText(Path.Combine(android, "MainApplication.cs"));
        Assert.Contains("public class MainApplication : MauiApplication", app);
        Assert.Contains("protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();", app);
        Assert.Contains("using Microsoft.Maui.Hosting;", app);
        Assert.DoesNotContain(r.Files, f => f.Action == MigrationFileAction.Added && f.OutputPath.EndsWith("MainApplication.cs", StringComparison.Ordinal));

        Assert.Contains("android:name=\"androidx.core.content.FileProvider\"", File.ReadAllText(Path.Combine(android, "AndroidManifest.xml")));
        Assert.Contains("parent=\"Theme.MaterialComponents.Light.DarkActionBar\"", File.ReadAllText(Path.Combine(android, "Resources/values/styles.xml")));
        var dialogs = File.ReadAllText(Path.Combine(android, "Resources/values/dialogs.xml"));
        Assert.Contains("parent=\"Theme.AppCompat.Light.Dialog\"", dialogs);
        Assert.Contains("parent=\"@style/Theme.MaterialComponents.NoActionBar\"", dialogs);
    }

    [Fact]
    public void Dependency_registered_by_simple_name_uses_the_class_in_the_same_file()
    {
        File.WriteAllText(Src("Contoso.Notes/Services/IPhotoStore.cs"), "namespace Contoso.Notes.Services\n{\n    public interface IPhotoStore { }\n}\n");
        foreach (var (head, ns) in new[] { ("Contoso.Notes.Android", "Contoso.Notes.Droid.Photos"), ("Contoso.Notes.iOS", "Contoso.Notes.iOS.Photos") })
        {
            WriteSource($"{head}/Photos/PhotoStore.cs", $$"""
using Contoso.Notes.Services;
using Xamarin.Forms;

[assembly: Dependency(typeof(PhotoStore))]

namespace {{ns}}
{
    public class PhotoStore : IPhotoStore { }
}
""");
        }

        var program = File.ReadAllText(Path.Combine(SharedOut(Migrate()), "MauiProgram.cs"));
        Assert.Contains("AddSingleton<global::Contoso.Notes.Services.IPhotoStore, global::Contoso.Notes.Droid.Photos.PhotoStore>()", program);
        Assert.Contains("AddSingleton<global::Contoso.Notes.Services.IPhotoStore, global::Contoso.Notes.iOS.Photos.PhotoStore>()", program);
        Assert.DoesNotContain("global::PhotoStore", program);
    }

    [Theory]
    [InlineData(XamarinProjectLayout.SingleProject)]
    [InlineData(XamarinProjectLayout.MultiProject)]
    public void Shared_projects_markup_toolkit_and_test_cloud_agent_are_migrated(XamarinProjectLayout layout)
    {
        WriteSource("Contoso.Notes.Common/Contoso.Notes.Common.shproj", "<Project />\n");
        WriteSource("Contoso.Notes.Common/Contoso.Notes.Common.projitems", """
<?xml version="1.0" encoding="utf-8"?>
<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <ItemGroup>
    <Folder Include="$(MSBuildThisFileDirectory)Models\" />
  </ItemGroup>
  <ItemGroup>
    <Compile Include="$(MSBuildThisFileDirectory)Models\Tag.cs" />
    <EmbeddedResource Include="$(MSBuildThisFileDirectory)Data\seed.json" />
  </ItemGroup>
</Project>
""");
        WriteSource("Contoso.Notes.Common/Models/Tag.cs",
            "using Xamarin.Forms;\n\nnamespace Contoso.Notes.Common\n{\n    public class Tag { public Color Tint { get; set; } }\n}\n");
        WriteSource("Contoso.Notes.Common/Data/seed.json", "[]\n");
        WriteSource("Contoso.Notes/Views/MarkupPage.cs",
            "using Xamarin.CommunityToolkit.Markup;\nusing static Xamarin.CommunityToolkit.Markup.GridRowsColumns;\n\nnamespace Contoso.Notes.Views\n{\n    class MarkupPage { }\n}\n");
        const string import = "  <Import Project=\"..\\Contoso.Notes.Common\\Contoso.Notes.Common.projitems\" Label=\"Shared\" />\n";
        var sharedProject = Src("Contoso.Notes/Contoso.Notes.csproj");
        File.WriteAllText(sharedProject, File.ReadAllText(sharedProject)
            .Replace("</Project>", import + "</Project>")
            .Replace("<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />",
                "<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />\n    <PackageReference Include=\"Xamarin.CommunityToolkit.Markup\" Version=\"1.3.1\" />"));
        InsertIntoProject("Contoso.Notes.iOS/Contoso.Notes.iOS.csproj",
            "  <ItemGroup>\n    <PackageReference Include=\"Xamarin.TestCloud.Agent\" Version=\"0.22.1\" />\n  </ItemGroup>\n" + import);
        var appDelegatePath = Src("Contoso.Notes.iOS/AppDelegate.cs");
        File.WriteAllText(appDelegatePath, File.ReadAllText(appDelegatePath)
            .Replace("global::Xamarin.Forms.Forms.Init();", "Xamarin.Calabash.Start();\n            global::Xamarin.Forms.Forms.Init();"));

        var r = Migrate(layout, "shproj-" + layout);
        var sharedOut = SharedOut(r);

        var tag = File.ReadAllText(Path.Combine(sharedOut, "Contoso.Notes.Common/Models/Tag.cs"));
        Assert.Contains("using Microsoft.Maui.Controls;", tag);
        Assert.Single(Directory.GetFiles(r.OutputDirectory, "Tag.cs", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(sharedOut, "Contoso.Notes.Common/Contoso.Notes.Common.projitems")));

        var projects = string.Join("\n", Directory.GetFiles(r.OutputDirectory, "*.csproj", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Matches(@"<EmbeddedResource Include=""[^""]*Contoso\.Notes\.Common[\\/]Data[\\/]seed\.json""", projects);
        Assert.Contains("<PackageReference Include=\"CommunityToolkit.Maui.Markup\" Version=\"9.0.0\" />", projects);
        Assert.DoesNotContain("Xamarin.CommunityToolkit.Markup", projects);
        Assert.DoesNotContain("TestCloud", projects);

        var program = File.ReadAllText(Path.Combine(sharedOut, "MauiProgram.cs"));
        Assert.Contains("using CommunityToolkit.Maui.Markup;", program);
        Assert.Contains(".UseMauiCommunityToolkitMarkup();", program);
        Assert.Equal(
            "using CommunityToolkit.Maui.Markup;\nusing static CommunityToolkit.Maui.Markup.GridRowsColumns;\n\nnamespace Contoso.Notes.Views\n{\n    class MarkupPage { }\n}\n",
            File.ReadAllText(Path.Combine(sharedOut, "Views/MarkupPage.cs")));
        Assert.DoesNotContain(r.Gaps, g => g.Subject == "Xamarin.CommunityToolkit.Markup");

        var appDelegate = Directory.GetFiles(r.OutputDirectory, "AppDelegate.cs", SearchOption.AllDirectories).Single();
        Assert.DoesNotContain("Calabash", File.ReadAllText(appDelegate));
    }

    private void WriteSource(string relative, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Src(relative))!);
        File.WriteAllBytes(Src(relative), bytes);
    }

    private void WriteSource(string relative, string text) => WriteSource(relative, System.Text.Encoding.UTF8.GetBytes(text));

    private void InsertIntoProject(string relative, string items)
    {
        var path = Src(relative);
        var text = File.ReadAllText(path);
        File.WriteAllText(path, text.Replace("  <Import Project=", items + "  <Import Project=", StringComparison.Ordinal));
    }

    [Fact]
    public void CSharp_rewriter_qualifies_platform_configuration_markers()
    {
        const string source = "using Xamarin.Forms.PlatformConfiguration;\n\nnamespace Demo\n{\n    class A { void Go(Xamarin.Forms.NavigationPage p) { p.On<iOS>(); p.On<Android>(); p.On<Demo.Other>(); } }\n}\n";
        var report = XamarinCSharpRewriter.Rewrite(source, new XamarinCSharpContext(XamarinProjectKind.Shared, "Demo", new Dictionary<string, string>()));
        Assert.Contains("p.On<global::Microsoft.Maui.Controls.PlatformConfiguration.iOS>();", report.NewText);
        Assert.Contains("p.On<global::Microsoft.Maui.Controls.PlatformConfiguration.Android>();", report.NewText);
        Assert.Contains("p.On<Demo.Other>();", report.NewText);
    }

    [Fact]
    public void CSharp_rewriter_reports_collection_synchronization_as_a_gap()
    {
        const string source = "using Xamarin.Forms;\n\nclass Vm\n{\n    Vm() { BindingBase.EnableCollectionSynchronization(Items, null, null); }\n}\n";
        var report = XamarinCSharpRewriter.Rewrite(source, new XamarinCSharpContext(XamarinProjectKind.Shared, "Demo", new Dictionary<string, string>()));
        var (message, line) = Assert.Single(report.Gaps);
        Assert.Contains("EnableCollectionSynchronization", message);
        Assert.Equal(5, line);
    }

    [Fact]
    public void CSharp_rewriter_maps_android_support_usings_to_androidx()
    {
        const string source = "using Android.Support.V7.App;\nusing Android.Support.V4.Content;\nusing Android.Support.Design.Widget;\n\nclass A { }\n";
        var report = XamarinCSharpRewriter.Rewrite(source, new XamarinCSharpContext(XamarinProjectKind.Android, "Demo", new Dictionary<string, string>()));
        Assert.Equal("using AndroidX.AppCompat.App;\nusing AndroidX.Core.Content;\nusing Android.Support.Design.Widget;\n\nclass A { }\n", report.NewText);
    }

    [XamarinBuildFact]
    public void Migrated_app_builds_for_android_in_both_layouts()
    {
        foreach (var layout in new[] { XamarinProjectLayout.SingleProject, XamarinProjectLayout.MultiProject })
        {
            var r = Migrate(layout, "build-" + layout);
            var project = layout == XamarinProjectLayout.SingleProject
                ? Path.Combine(SharedOut(r), "Contoso.Notes.csproj")
                : Path.Combine(r.OutputDirectory, "Contoso.Notes.Android/Contoso.Notes.Android.csproj");
            var (exit, log) = RunDotnet(r.OutputDirectory, $"build \"{project}\" -f net11.0-android -nologo -v:q -nodeReuse:false");
            Assert.True(exit == 0, $"{layout} build failed:\n{log}");
        }
    }

    [XamarinFixtureExportFact]
    public void Fixture_is_exported_for_manual_runs()
    {
        var dir = Environment.GetEnvironmentVariable(XamarinFixtureExportFactAttribute.Variable)!;
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
        XamarinFixture.WriteTo(dir);
        Assert.Contains(XamarinProjectScanner.Scan(dir), p => p.Kind == XamarinProjectKind.Shared);
    }

    private static (int Exit, string Log) RunDotnet(string workingDir, string arguments)
    {
        var psi = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    private static SortedDictionary<string, string> Snapshot(string dir) =>
        new(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(
                f => Path.GetRelativePath(dir, f).Replace('\\', '/'),
                f => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))),
            StringComparer.Ordinal);
}

/// <summary>Runs only when <c>TALKDSL_XAMARIN_BUILD=1</c> (needs the MAUI Android workload; slow).</summary>
public sealed class XamarinBuildFactAttribute : FactAttribute
{
    public XamarinBuildFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TALKDSL_XAMARIN_BUILD") != "1")
            Skip = "Set TALKDSL_XAMARIN_BUILD=1 to build the migrated fixture with the MAUI Android workload.";
    }
}

/// <summary>Runs only when <c>TALKDSL_XAMARIN_FIXTURE_DIR</c> is set; writes the Xamarin fixture there for CLI / dashboard runs.</summary>
public sealed class XamarinFixtureExportFactAttribute : FactAttribute
{
    public const string Variable = "TALKDSL_XAMARIN_FIXTURE_DIR";

    public XamarinFixtureExportFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable}=<folder> to write the synthetic Xamarin.Forms fixture to disk.";
    }
}
