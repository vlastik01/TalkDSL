namespace SimpleFlyoutMaui;

public partial class SimpleFlyoutPage : FlyoutPage
{
    public SimpleFlyoutPage()
    {
        InitializeComponent();
        BindingContext = new ViewModels.SimpleFlyoutViewModel();
    }
}
