namespace FlyoutShellMaui;

public partial class AppFlyoutPage : FlyoutPage
{
    public AppFlyoutPage()
    {
        InitializeComponent();
        BindingContext = new ViewModels.FlyoutShellViewModel();

        // Mac Catalyst / tablet idioms require NavigationPage as Detail for IsPresented toggles.
        // Applied here so XAML stays free of x:Arguments (which the SmallSharp migrator would treat as a control).
        if (Detail is ContentPage detailPage && Detail is not NavigationPage)
            Detail = new NavigationPage(detailPage);
    }
}
