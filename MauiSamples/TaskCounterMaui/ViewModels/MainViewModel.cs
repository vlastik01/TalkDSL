using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TaskCounterMaui.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly HttpClient _http = new();

    [ObservableProperty]
    private int _count = 0;

    [ObservableProperty]
    private int _step = 1;

    [ObservableProperty]
    private string _newTaskText = "";

    [ObservableProperty]
    private string _status = "Ready";

    [ObservableProperty]
    private string _quoteResponse = "Click Fetch Quote";

    [ObservableProperty]
    private bool _darkMode = true;

    public ObservableCollection<string> Tasks { get; } = new()
    {
        "Audit MAUI XAML",
        "Convert ViewModel to MVU"
    };

    [RelayCommand]
    private void Increment()
    {
        Count += Step;
    }

    [RelayCommand]
    private void Decrement()
    {
        Count -= Step;
    }

    [RelayCommand]
    private void Reset()
    {
        Count = 0;
        Status = "Counter reset";
    }

    [RelayCommand]
    private void AddTask()
    {
        if (string.IsNullOrWhiteSpace(NewTaskText))
            return;

        Tasks.Add(NewTaskText);
        NewTaskText = "";
        Status = "Task added";
    }

    [RelayCommand]
    private void RemoveLastTask()
    {
        if (Tasks.Count > 0)
        {
            Tasks.RemoveAt(Tasks.Count - 1);
        }
    }

    [RelayCommand]
    private async Task FetchQuoteAsync()
    {
        try
        {
            Status = "Fetching...";
            var body = await _http.GetStringAsync("https://httpbin.org/uuid");
            QuoteResponse = body;
            Status = "Loaded";
        }
        catch (Exception ex)
        {
            QuoteResponse = ex.Message;
            Status = "Error";
        }
    }
}
