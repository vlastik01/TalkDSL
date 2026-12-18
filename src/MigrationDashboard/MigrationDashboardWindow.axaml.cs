using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MigrationDashboard.ViewModels;

namespace MigrationDashboard;

public partial class MigrationDashboardWindow : Window
{
    private MigrationDashboardViewModel? _viewModel;

    public MigrationDashboardWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.LogAppended -= OnLogAppended;
        }
        _viewModel = DataContext as MigrationDashboardViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.LogAppended += OnLogAppended;
        }
    }

    // AvaloniaEdit's Text is not a bindable property.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MigrationDashboardViewModel.DiffText))
            DiffEditor.Text = _viewModel?.DiffText ?? "";
    }

    private void OnLogAppended(object? sender, string line)
    {
        if (_viewModel is { LogLines.Count: > 0 } vm)
            LogList.ScrollIntoView(vm.LogLines.Count - 1);
    }

    private async void OnBrowseSource(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("Xamarin.Forms solution folder") is { } path && _viewModel is not null)
            _viewModel.SourceDirectory = path;
    }

    private async void OnBrowseOutput(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("Output folder") is { } path && _viewModel is not null)
            _viewModel.OutputDirectory = path;
    }

    private async Task<string?> PickFolderAsync(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
}
