namespace SimpleFlyoutMaui;

public partial class SimpleFlyoutPage : FlyoutPage
{
    public SimpleFlyoutPage()
    {
        InitializeComponent();
        BindingContext = new ViewModels.SimpleFlyoutViewModel();

        if (Detail is ContentPage detailPage && Detail is not NavigationPage)
            Detail = new NavigationPage(detailPage);
    }
}
