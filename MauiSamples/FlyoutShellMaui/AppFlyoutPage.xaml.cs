namespace FlyoutShellMaui;

public partial class AppFlyoutPage : FlyoutPage
{
    public AppFlyoutPage()
    {
        InitializeComponent();
        BindingContext = new ViewModels.FlyoutShellViewModel();

        // Mac Catalyst / tablet idioms require NavigationPage as Detail for IsPresented toggles.
        // Applied here so XAML stays free of x:Arguments (which the SmallSharp migrator would treat as a control).
        // Also force a visible nav bar — Android often drops the Flyout hamburger otherwise.
        if (Detail is ContentPage detailPage && Detail is not NavigationPage)
        {
            NavigationPage.SetHasNavigationBar(detailPage, true);
            Detail = new NavigationPage(detailPage)
            {
                BarBackgroundColor = Color.FromArgb("#FFFFFF"),
                BarTextColor = Color.FromArgb("#1C1C1E")
            };
        }
    }
}
