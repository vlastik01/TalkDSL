using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SmalltalkBrowser.ViewModels;
using St2Native.Core.Workspace;

namespace SmalltalkBrowser;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var projectDir = Program.InitialProjectPath ?? FindSampleAppDirectory();
            var workspace = new SmalltalkWorkspace(projectDir);
            workspace.RebuildAllTargets();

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
