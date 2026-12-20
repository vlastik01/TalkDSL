using St2Native.Core.AppIr;
using St2Native.Core.AppIrBridge;
using Xunit;

namespace St2Native.Core.Tests;

public class AppIrToMauiTests
{
    [Fact]
    public void WriteProject_prints_talkdsl_and_writes_a_maui_host()
    {
        var root = Path.Combine(Path.GetTempPath(), "appir-maui-" + Guid.NewGuid().ToString("N"));
        var talk = Path.Combine(root, "errands");
        var maui = Path.Combine(root, "maui");
        try
        {
            CopyProject(Path.Combine(RepoRoot(), "tutorials", "Errands"), talk);
            var doc = TalkDslToAppIr.LiftProject(talk, out _);
            var docPath = Path.Combine(talk, "Errands.appir.json");
            MauiToAppIr.Save(doc, docPath);

            var result = AppIrPipeline.WriteMaui(doc, docPath, maui);

            Assert.True(File.Exists(result.ProjectFile));
            Assert.True(File.Exists(Path.Combine(maui, "TalkDsl", "Shared", "Errands.st")));
            Assert.True(File.Exists(Path.Combine(maui, "TalkDslMauiPage.cs")));
            Assert.True(File.Exists(Path.Combine(maui, "TalkDslMauiRenderer.cs")));
            Assert.True(File.Exists(Path.Combine(maui, "Platforms", "MacCatalyst", "SceneDelegate.cs")));
            Assert.Contains("UIApplicationSceneManifest", File.ReadAllText(Path.Combine(maui, "Platforms", "MacCatalyst", "Info.plist")));
            Assert.True(File.Exists(Path.Combine(maui, "TalkDslFiles.txt")));
            Assert.Contains("ErrandsApp", File.ReadAllText(Path.Combine(maui, "App.xaml.cs")));
            Assert.Contains("net11.0-android", File.ReadAllText(result.ProjectFile));
            Assert.Contains("maccatalyst'\">17.0", File.ReadAllText(result.ProjectFile));
            Assert.Contains("TalkDslMauiRenderer", File.ReadAllText(Path.Combine(maui, "TalkDslMauiRenderer.cs")));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }

    private static void CopyProject(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "TalkDSL.sln"))) return dir;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new InvalidOperationException("TalkDSL.sln not found.");
    }
}
