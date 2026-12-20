using System.Reflection;
using System.Text;
using St2Native.Core.AppIr;

namespace St2Native.Core.AppIrBridge;

public sealed record AppIrMauiResult(string OutputDirectory, string ProjectFile, string TalkDslDirectory, int SupportFilesCopied);

/// <summary>
/// Writes a MAUI app from an AppIr document. The document is printed back to TalkDSL,
/// then a MAUI host runs that TalkDSL and draws the widget tree. Raw views and actions
/// stay intact, including apps whose AppIr views were kept as TalkDSL source.
/// </summary>
public static class AppIrToMaui
{
    public static AppIrMauiResult WriteProject(AppIrDocument doc, string documentPath, string outputDirectory)
    {
        if (doc.App is null)
            throw new InvalidOperationException("AppIr document has no app section to write as MAUI.");

        var outDir = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outDir);
        var talkDslDir = Path.Combine(outDir, "TalkDsl");
        AppIrPipeline.WriteTalkDsl(doc, documentPath, talkDslDir, out var copied);
        WriteTalkDslManifest(talkDslDir, Path.Combine(outDir, "TalkDslFiles.txt"));

        var name = Sanitize(doc.Name);
        var appClass = string.IsNullOrWhiteSpace(doc.App.ClassName) ? name + "App" : doc.App.ClassName;
        var coreProj = FindCoreProject();

        Write(outDir, name + ".Maui.csproj", ProjectFile(name, coreProj));
        Write(outDir, "MauiProgram.cs", MauiProgram(name));
        Write(outDir, "App.xaml", AppXaml(name));
        Write(outDir, "App.xaml.cs", AppXamlCs(name, appClass));
        Write(outDir, "TalkDslMauiPage.cs", ReadHost("TalkDslMauiPage.cs"));
        Write(outDir, "TalkDslMauiRenderer.cs", ReadHost("TalkDslMauiRenderer.cs"));
        WritePlatforms(outDir, name);
        Write(outDir, "README.md", Readme(name, appClass));

        return new AppIrMauiResult(outDir, Path.Combine(outDir, name + ".Maui.csproj"), talkDslDir, copied);
    }

    private static void WritePlatforms(string outDir, string name)
    {
        Write(outDir, Path.Combine("Platforms", "Android", "MainActivity.cs"), $$"""
            using Android.App;
            using Android.Content.PM;

            namespace {{name}}.Maui;

            [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
            public class MainActivity : MauiAppCompatActivity
            {
            }
            """);
        Write(outDir, Path.Combine("Platforms", "Android", "MainApplication.cs"), $$"""
            using Android.App;
            using Android.Runtime;

            namespace {{name}}.Maui;

            [Application]
            public class MainApplication : MauiApplication
            {
                public MainApplication(IntPtr handle, JniHandleOwnership ownership)
                    : base(handle, ownership)
                {
                }

                protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
            }
            """);
        Write(outDir, Path.Combine("Platforms", "Android", "AndroidManifest.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <manifest xmlns:android="http://schemas.android.com/apk/res/android">
              <application android:allowBackup="true" android:supportsRtl="true" />
              <uses-permission android:name="android.permission.ACCESS_NETWORK_STATE" />
              <uses-permission android:name="android.permission.INTERNET" />
            </manifest>
            """);
        Write(outDir, Path.Combine("Platforms", "MacCatalyst", "Program.cs"), $$"""
            using UIKit;

            namespace {{name}}.Maui;

            public class Program
            {
                static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
            }
            """);
        Write(outDir, Path.Combine("Platforms", "MacCatalyst", "AppDelegate.cs"), $$"""
            using Foundation;

            namespace {{name}}.Maui;

            [Register("AppDelegate")]
            public class AppDelegate : MauiUIApplicationDelegate
            {
                protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
            }
            """);
        Write(outDir, Path.Combine("Platforms", "MacCatalyst", "SceneDelegate.cs"), $$"""
            using Foundation;

            namespace {{name}}.Maui;

            [Register("SceneDelegate")]
            public class SceneDelegate : MauiUISceneDelegate
            {
            }
            """);
        Write(outDir, Path.Combine("Platforms", "MacCatalyst", "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>UIDeviceFamily</key>
              <array>
                <integer>2</integer>
              </array>
              <key>UIRequiredDeviceCapabilities</key>
              <array>
                <string>arm64</string>
              </array>
              <key>UISupportedInterfaceOrientations</key>
              <array>
                <string>UIInterfaceOrientationPortrait</string>
                <string>UIInterfaceOrientationLandscapeLeft</string>
                <string>UIInterfaceOrientationLandscapeRight</string>
              </array>
              <key>UIApplicationSceneManifest</key>
              <dict>
                <key>UIApplicationSupportsMultipleScenes</key>
                <false/>
                <key>UISceneConfigurations</key>
                <dict>
                  <key>UIWindowSceneSessionRoleApplication</key>
                  <array>
                    <dict>
                      <key>UISceneConfigurationName</key>
                      <string>__MAUI_DEFAULT_SCENE_CONFIGURATION__</string>
                      <key>UISceneDelegateClassName</key>
                      <string>SceneDelegate</string>
                    </dict>
                  </array>
                </dict>
              </dict>
            </dict>
            </plist>
            """);
        Write(outDir, Path.Combine("Platforms", "iOS", "Program.cs"), $$"""
            using UIKit;

            namespace {{name}}.Maui;

            public class Program
            {
                static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
            }
            """);
        Write(outDir, Path.Combine("Platforms", "iOS", "AppDelegate.cs"), $$"""
            using Foundation;

            namespace {{name}}.Maui;

            [Register("AppDelegate")]
            public class AppDelegate : MauiUIApplicationDelegate
            {
                protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
            }
            """);
        Write(outDir, Path.Combine("Platforms", "iOS", "SceneDelegate.cs"), $$"""
            using Foundation;

            namespace {{name}}.Maui;

            [Register("SceneDelegate")]
            public class SceneDelegate : MauiUISceneDelegate
            {
            }
            """);
        Write(outDir, Path.Combine("Platforms", "iOS", "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>LSRequiresIPhoneOS</key>
              <true/>
              <key>UIDeviceFamily</key>
              <array>
                <integer>1</integer>
                <integer>2</integer>
              </array>
              <key>UIRequiredDeviceCapabilities</key>
              <array>
                <string>arm64</string>
              </array>
              <key>UISupportedInterfaceOrientations</key>
              <array>
                <string>UIInterfaceOrientationPortrait</string>
                <string>UIInterfaceOrientationLandscapeLeft</string>
                <string>UIInterfaceOrientationLandscapeRight</string>
              </array>
              <key>UIApplicationSceneManifest</key>
              <dict>
                <key>UIApplicationSupportsMultipleScenes</key>
                <false/>
                <key>UISceneConfigurations</key>
                <dict>
                  <key>UIWindowSceneSessionRoleApplication</key>
                  <array>
                    <dict>
                      <key>UISceneConfigurationName</key>
                      <string>__MAUI_DEFAULT_SCENE_CONFIGURATION__</string>
                      <key>UISceneDelegateClassName</key>
                      <string>SceneDelegate</string>
                    </dict>
                  </array>
                </dict>
              </dict>
            </dict>
            </plist>
            """);
    }

    private static string ProjectFile(string name, string coreProj) => $$"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFrameworks>net11.0-android;net11.0-maccatalyst</TargetFrameworks>
            <OutputType>Exe</OutputType>
            <RootNamespace>{{name}}.Maui</RootNamespace>
            <UseMaui>true</UseMaui>
            <SingleProject>true</SingleProject>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <ApplicationTitle>{{name}}</ApplicationTitle>
            <ApplicationId>com.talkdsl.{{name.ToLowerInvariant()}}</ApplicationId>
            <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
            <ApplicationVersion>1</ApplicationVersion>
            <SupportedOSPlatformVersion Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'">24.0</SupportedOSPlatformVersion>
            <SupportedOSPlatformVersion Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'maccatalyst'">17.0</SupportedOSPlatformVersion>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.0" />
          </ItemGroup>
          <ItemGroup>
            <ProjectReference Include="{{coreProj}}" />
          </ItemGroup>
          <ItemGroup>
            <MauiAsset Include="TalkDsl\**\*" LogicalName="TalkDsl/%(RecursiveDir)%(Filename)%(Extension)" />
            <MauiAsset Include="TalkDslFiles.txt" LogicalName="TalkDslFiles.txt" />
            <Content Include="TalkDsl\**\*" CopyToOutputDirectory="PreserveNewest" Condition="'$(TargetPlatformIdentifier)' != 'android'" />
          </ItemGroup>
        </Project>
        """;

    private static string MauiProgram(string name) => $$"""
        namespace {{name}}.Maui;

        public static class MauiProgram
        {
            public static MauiApp CreateMauiApp()
            {
                var builder = MauiApp.CreateBuilder();
                builder.UseMauiApp<App>();
                return builder.Build();
            }
        }
        """;

    private static string AppXaml(string name) => $$"""
        <?xml version="1.0" encoding="UTF-8" ?>
        <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     x:Class="{{name}}.Maui.App">
        </Application>
        """;

    private static string AppXamlCs(string name, string appClass) => $$"""
        using TalkDsl.MauiHost;

        namespace {{name}}.Maui;

        public partial class App : Application
        {
            public App()
            {
                InitializeComponent();
            }

            protected override Window CreateWindow(IActivationState? activationState)
                => new(new TalkDslMauiPage(TalkDslProjectRoot.Resolve(), "{{appClass}}"));
        }

        internal static class TalkDslProjectRoot
        {
            public static string Resolve()
            {
                foreach (var candidate in new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "TalkDsl"),
                    Path.Combine(AppContext.BaseDirectory, "..", "Resources", "TalkDsl")
                })
                {
                    var root = Path.GetFullPath(candidate);
                    if (File.Exists(Path.Combine(root, "Projects", "Projects.st")))
                        return root;
                }

                var dest = Path.Combine(FileSystem.AppDataDirectory, "TalkDsl");
                Directory.CreateDirectory(dest);
                ExtractAssets(dest).GetAwaiter().GetResult();
                return dest;
            }

            private static async Task ExtractAssets(string dest)
            {
                foreach (var relative in await ReadManifest())
                    await CopyAsset("TalkDsl/" + relative.Replace('\\', '/'), Path.Combine(dest, relative.Replace('/', Path.DirectorySeparatorChar)));
            }

            private static async Task<string[]> ReadManifest()
            {
                try
                {
                    await using var input = await FileSystem.OpenAppPackageFileAsync("TalkDslFiles.txt");
                    using var reader = new StreamReader(input);
                    var text = await reader.ReadToEndAsync();
                    return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                }
                catch (FileNotFoundException)
                {
                    return Array.Empty<string>();
                }
            }

            private static async Task CopyAsset(string logical, string target)
            {
                await using var input = await FileSystem.OpenAppPackageFileAsync(logical);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var output = File.Create(target);
                await input.CopyToAsync(output);
            }
        }
        """;

    private static string Readme(string name, string appClass) => $$"""
        # {{name}} MAUI

        Generated from AppIr. The TalkDSL project is in `TalkDsl/`. The MAUI host runs `{{appClass}}` and draws its widget tree.

        ```bash
        dotnet build {{name}}.Maui.csproj -f net11.0-maccatalyst
        dotnet build {{name}}.Maui.csproj -f net11.0-android
        ```
        """;

    private static string ReadHost(string fileName)
    {
        var asm = typeof(AppIrToMaui).Assembly;
        var resource = "St2Native.Core.AppIrBridge.MauiHost." + fileName;
        using var stream = asm.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Missing MAUI host resource " + resource);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string FindCoreProject()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "src", "St2Native.Core", "St2Native.Core.csproj");
            if (File.Exists(candidate)) return candidate;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        var asm = Path.GetDirectoryName(typeof(AppIrToMaui).Assembly.Location) ?? "";
        dir = asm;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "src", "St2Native.Core", "St2Native.Core.csproj");
            if (File.Exists(candidate)) return candidate;
            var sibling = Path.Combine(dir, "St2Native.Core.csproj");
            if (File.Exists(sibling)) return sibling;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new InvalidOperationException("Could not find St2Native.Core.csproj for the generated MAUI project.");
    }

    private static void WriteTalkDslManifest(string talkDslDir, string manifestPath)
    {
        var lines = Directory.EnumerateFiles(talkDslDir, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(talkDslDir, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal);
        File.WriteAllLines(manifestPath, lines);
    }

    private static string Sanitize(string name)
    {
        var cleaned = new string((name ?? "App").Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "App" : cleaned;
    }

    private static void Write(string root, string relative, string contents)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents.Replace("\r\n", "\n"));
    }
}
