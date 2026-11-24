using TaskCounterMaui.ViewModels;

namespace TaskCounterMaui;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        BindingContext = new MainViewModel();
    }
}
