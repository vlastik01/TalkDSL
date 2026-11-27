using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BehaviorsEffectsMaui.ViewModels;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _status = "Ready — try Behaviors & Effects below.";

    [ObservableProperty]
    private string _email = "";

    [ObservableProperty]
    private string _notes = "Select-all demo text";

    [ObservableProperty]
    private int _tapCount;

    [ObservableProperty]
    private bool _highlightOn;

    [RelayCommand]
    private void IncrementTap()
    {
        TapCount++;
        Status = $"EventToCommandBehavior fired. Taps: {TapCount}";
    }

    [RelayCommand]
    private void SubmitEmail()
    {
        Status = string.IsNullOrWhiteSpace(Email)
            ? "Email Entry Completed — empty."
            : $"Email Entry Completed — '{Email}'";
    }

    [RelayCommand]
    private void ToggleHighlight()
    {
        HighlightOn = !HighlightOn;
        Status = HighlightOn ? "Highlight effect ON" : "Highlight effect OFF";
    }

    [RelayCommand]
    private void ClearStatus()
    {
        Status = "Cleared.";
        TapCount = 0;
        Email = "";
        Notes = "";
        HighlightOn = false;
    }
}
