using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimpleFlyoutMaui.ViewModels;

public partial class SimpleFlyoutViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isFlyoutOpen = false;

    [ObservableProperty]
    private string _route = "Home";

    public ObservableCollection<string> MenuItems { get; } = new()
    {
        "Home",
        "Tasks"
    };

    [RelayCommand]
    private void ToggleFlyout() => IsFlyoutOpen = !IsFlyoutOpen;

    [RelayCommand]
    private void CloseFlyout() => IsFlyoutOpen = false;

    [RelayCommand]
    private void SelectHome()
    {
        Route = "Home";
        IsFlyoutOpen = false;
    }

    [RelayCommand]
    private void SelectTasks()
    {
        Route = "Tasks";
        IsFlyoutOpen = false;
    }
}
