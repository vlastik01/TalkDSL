using BehaviorsEffectsMaui.ViewModels;

namespace BehaviorsEffectsMaui;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        BindingContext = new MainViewModel();
    }
}
