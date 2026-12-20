using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class ExternalSourceReloadTests
{
    [Fact]
    public void External_st_write_is_picked_up_by_the_interpreter()
    {
        var dir = Path.Combine(Path.GetTempPath(), "talkdsl-reload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "ReloadProbe.st");
        try
        {
            File.WriteAllText(file, ProbeSource(1));
            var workspace = new SmalltalkWorkspace(dir);
            var probe = workspace.Interpreter.Instantiate("ReloadProbe");
            Assert.Equal(1d, Convert.ToDouble(workspace.Interpreter.SendMessage(probe, "answer")));

            Assert.False(workspace.TryReloadIfSourcesChanged());

            File.WriteAllText(file, ProbeSource(2));
            Assert.True(workspace.TryReloadIfSourcesChanged());
            Assert.Equal(2d, Convert.ToDouble(workspace.Interpreter.SendMessage(probe, "answer")));
            Assert.False(workspace.TryReloadIfSourcesChanged());
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Watcher_reports_an_external_st_write()
    {
        var dir = Path.Combine(Path.GetTempPath(), "talkdsl-watch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "ReloadProbe.st");
        File.WriteAllText(file, ProbeSource(1));
        using var seen = new ManualResetEventSlim(false);
        try
        {
            using var watcher = new StSourceWatcher(dir, () => seen.Set(), debounceMs: 50);
            Thread.Sleep(100);
            File.WriteAllText(file, ProbeSource(3));
            Assert.True(seen.Wait(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Watcher_reports_a_migration_gap_markdown_write()
    {
        var dir = Path.Combine(Path.GetTempPath(), "talkdsl-gap-watch-" + Guid.NewGuid().ToString("N"));
        var gaps = Path.Combine(dir, "MigrationGaps");
        Directory.CreateDirectory(gaps);
        var file = Path.Combine(gaps, "CardView.md");
        File.WriteAllText(file, "# open\n");
        using var seen = new ManualResetEventSlim(false);
        try
        {
            using var watcher = new StSourceWatcher(dir, () => seen.Set(), debounceMs: 50);
            Thread.Sleep(100);
            File.WriteAllText(file, "# resolved\n- **Status:** Resolved\n");
            Assert.True(seen.Wait(TimeSpan.FromSeconds(5)));
            Assert.True(StSourceWatcher.IsWatchedPath(file));
            Assert.False(StSourceWatcher.IsWatchedPath(Path.Combine(dir, "notes.md")));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Gaps_refresh_reloads_from_disk_and_announces()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);

        var axaml = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml"));
        var window = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "MainWindow.axaml.cs"));
        var vm = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "ViewModels", "SystemBrowserViewModel.cs"));

        Assert.Contains("Name=\"RefreshMigrationGapsButton\"", axaml, StringComparison.Ordinal);
        Assert.Contains("Name=\"RefreshHostParityGapsButton\"", axaml, StringComparison.Ordinal);
        Assert.Contains("RefreshMigrationGapsButton.Click", window, StringComparison.Ordinal);
        Assert.Contains("RefreshHostParityGapsButton.Click", window, StringComparison.Ordinal);
        Assert.Contains("vm.LoadMigrationGaps();", window, StringComparison.Ordinal);
        Assert.Contains("RefreshMigrationGapsFromUi", vm, StringComparison.Ordinal);
        Assert.Contains("Reloaded migration gaps:", vm, StringComparison.Ordinal);
        Assert.Contains("Reloaded host gaps:", vm, StringComparison.Ordinal);
    }

    private static string ProbeSource(int answer) =>
        "SmalltalkObject subclass: #ReloadProbe\n" +
        "    instanceVariableNames: ''\n" +
        "    classVariableNames: ''.\n" +
        "\n" +
        "ReloadProbe >> answer [\n" +
        "    ^ " + answer + "\n" +
        "]\n";
}
