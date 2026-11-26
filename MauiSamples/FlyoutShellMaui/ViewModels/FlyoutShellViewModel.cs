using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FlyoutShellMaui.ViewModels;

public partial class FlyoutShellViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isFlyoutOpen = false;

    [ObservableProperty]
    private string _route = "Home";

    public ObservableCollection<string> MenuItems { get; } = new()
    {
        "Home",
        "Tasks",
        "Settings"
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
        FlyoutChrome.ApplyStatusBar("Home");
    }

    [RelayCommand]
    private void SelectTasks()
    {
        Route = "Tasks";
        IsFlyoutOpen = false;
        FlyoutChrome.ApplyStatusBar("Tasks");
    }

    [RelayCommand]
    private void SelectSettings()
    {
        Route = "Settings";
        IsFlyoutOpen = false;
        FlyoutChrome.ApplyStatusBar("Settings");
    }
}

public static class FlyoutChrome
{
    public static void ApplyStatusBar(string route)
    {
        var chrome = DependencyService.Get<IFlyoutChrome>();
        chrome?.ApplyStatusBar(route);
    }
}

public interface IFlyoutChrome
{
    void ApplyStatusBar(string route);
}
