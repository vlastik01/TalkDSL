namespace FlyoutShellMaui;

public partial class AppFlyoutPage : FlyoutPage
{
    public AppFlyoutPage()
    {
        InitializeComponent();
        BindingContext = new ViewModels.FlyoutShellViewModel();
    }
}
