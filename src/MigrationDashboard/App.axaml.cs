using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MigrationDashboard.ViewModels;

namespace MigrationDashboard;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MigrationDashboardWindow();
            var viewModel = new MigrationDashboardViewModel(new AvaloniaDashboardHost(window))
            {
                SourceDirectory = Program.InitialSourcePath ?? "",
                OutputDirectory = Program.InitialOutputPath ?? "",
            };
            if (!string.IsNullOrWhiteSpace(viewModel.OutputDirectory))
                viewModel.TryOpenExisting();
            window.DataContext = viewModel;
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
