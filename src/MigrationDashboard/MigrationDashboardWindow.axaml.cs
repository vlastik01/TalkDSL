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
            _viewModel.AppIr.PropertyChanged -= OnAppIrPropertyChanged;
        }
        _viewModel = DataContext as MigrationDashboardViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.LogAppended += OnLogAppended;
            _viewModel.AppIr.PropertyChanged += OnAppIrPropertyChanged;
        }
    }

    private void OnAppIrPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppIrPanelViewModel.DocumentJson))
            AppIrJsonEditor.Text = _viewModel?.AppIr.DocumentJson ?? "";
    }

    private async void OnBrowseAppIrSource(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        var title = _viewModel.AppIr.IsMauiSource ? "MAUI project folder" : "TalkDSL project folder";
        if (await PickFolderAsync(title) is { } path)
            _viewModel.AppIr.SourceDirectory = path;
    }

    private async void OnBrowseAppIrMauiOut(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("TalkDSL output folder") is { } path && _viewModel is not null)
            _viewModel.AppIr.MauiTalkDslDirectory = path;
    }

    private async void OnBrowseAppIrTalkDslOut(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("TalkDSL output folder") is { } path && _viewModel is not null)
            _viewModel.AppIr.TalkDslOutputDirectory = path;
    }

    private async void OnBrowseAppIrMauiProjectOut(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("MAUI output folder") is { } path && _viewModel is not null)
            _viewModel.AppIr.MauiOutputDirectory = path;
    }

    private async void OnBrowseAppIrEmitOut(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("Native output folder") is { } path && _viewModel is not null)
            _viewModel.AppIr.EmitOutputDirectory = path;
    }

    private async void OnBrowseAppIrDocument(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "AppIr document",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("AppIr document") { Patterns = new[] { "*.appir.json" } } }
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
        {
            _viewModel.AppIr.DocumentPath = path;
            if (_viewModel.AppIr.LoadDocumentCommand.CanExecute(null))
                _viewModel.AppIr.LoadDocumentCommand.Execute(null);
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
