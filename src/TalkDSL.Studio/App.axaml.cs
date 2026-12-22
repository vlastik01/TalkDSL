using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TalkDSL.Studio.ViewModels;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var projectDir = Program.InitialProjectPath ?? FindSampleAppDirectory();
            var workspace = new SmalltalkWorkspace(projectDir);
            try
            {
                workspace.RebuildAllTargets();
            }
            catch (Exception ex)
            {
                // Native emit must not take down the whole Studio; Live/browser still work.
                System.Diagnostics.Debug.WriteLine($"RebuildAllTargets failed: {ex}");
            }

            desktop.MainWindow = new MainWindow
            {
                DataContext = new SystemBrowserViewModel(workspace)
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static string FindSampleAppDirectory()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null)
        {
            var candidate = Path.Combine(dir, "SampleApp");
            if (Directory.Exists(candidate)) return candidate;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return "SampleApp";
    }
}
