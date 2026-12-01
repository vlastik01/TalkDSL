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

    private static string ProbeSource(int answer) =>
        "SmalltalkObject subclass: #ReloadProbe\n" +
        "    instanceVariableNames: ''\n" +
        "    classVariableNames: ''.\n" +
        "\n" +
        "ReloadProbe >> answer [\n" +
        "    ^ " + answer + "\n" +
        "]\n";
}
