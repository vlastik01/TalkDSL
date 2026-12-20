using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiLoginSignInMigrationTests
{
    [Fact]
    public void SignInAsync_validates_credentials_and_navigates_to_main()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-login-signin-" + Guid.NewGuid().ToString("N"));
        var mauiDir = Path.Combine(root, "maui");
        var outDir = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(mauiDir, "Views"));
        Directory.CreateDirectory(Path.Combine(mauiDir, "ViewModels"));
        Directory.CreateDirectory(Path.Combine(mauiDir, "Services"));

        File.WriteAllText(Path.Combine(mauiDir, "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <UseMaui>true</UseMaui>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "App.xaml"), """
            <Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.App" />
            """);
        File.WriteAllText(Path.Combine(mauiDir, "App.xaml.cs"), """
            namespace Test;
            public partial class App : Application
            {
                public App() { MainPage = new NavigationPage(new LoginView()); }
            }
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Views", "LoginView.xaml"), """
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         x:Class="Test.LoginView">
                <VerticalStackLayout>
                    <Entry Text="{Binding UserName.Value}" />
                    <Entry Text="{Binding Password.Value}" IsPassword="True" />
                    <Button Text="SIGN IN" Command="{Binding SignInCommand}" />
                </VerticalStackLayout>
            </ContentPage>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Views", "MainView.xaml"), """
            <FlyoutPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                        xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                        x:Class="Test.MainView">
                <FlyoutPage.Flyout>
                    <ContentPage Title="Menu" />
                </FlyoutPage.Flyout>
                <FlyoutPage.Detail>
                    <NavigationPage>
                        <x:Arguments>
                            <ContentPage Title="Home" />
                        </x:Arguments>
                    </NavigationPage>
                </FlyoutPage.Detail>
            </FlyoutPage>
            """);
        File.WriteAllText(Path.Combine(mauiDir, "ViewModels", "LoginViewModel.cs"), """
            using System.Threading.Tasks;
            using System.Windows.Input;
            using Microsoft.Maui.Controls;

            namespace Test;

            public class LoginViewModel : ViewModelBase
            {
                readonly IAuthenticationService authenticationService;
                ValidatableObject<string> userName;
                ValidatableObject<string> password;

                public bool IsValid { get; set; }
                public ValidatableObject<string> UserName
                {
                    get => userName;
                    set => SetProperty(ref userName, value);
                }
                public ValidatableObject<string> Password
                {
                    get => password;
                    set => SetProperty(ref password, value);
                }
                public ICommand SignInCommand => new AsyncCommand(SignInAsync);

                public LoginViewModel(IAuthenticationService authenticationService)
                {
                    this.authenticationService = authenticationService;
                    userName = new ValidatableObject<string>();
                    password = new ValidatableObject<string>();
                    AddValidations();
                }

                async Task SignInAsync()
                {
                    IsBusy = true;
                    IsValid = Validate();
                    if (IsValid)
                    {
                        var isAuth = await authenticationService.LoginAsync(UserName.Value, Password.Value);
                        if (isAuth)
                        {
                            IsBusy = false;
                            await NavigationService.NavigateToAsync<MainViewModel>();
                        }
                    }
                    MessagingCenter.Send(this, "SignInRequested");
                    IsBusy = false;
                }

                void AddValidations()
                {
                    userName.Validations.Add(new IsNotNullOrEmptyRule<string>());
                    userName.Validations.Add(new EmailRule());
                    password.Validations.Add(new IsNotNullOrEmptyRule<string>());
                }

                bool Validate()
                {
                    var isValidUser = userName.Validate();
                    var isValidPassword = password.Validate();
                    return isValidUser && isValidPassword;
                }
            }

            public class MainViewModel : ViewModelBase { }
            public class ViewModelBase
            {
                public bool IsBusy { get; set; }
                protected bool SetProperty<T>(ref T storage, T value) { storage = value; return true; }
            }
            public class ValidatableObject<T>
            {
                public T Value { get; set; }
                public System.Collections.Generic.List<object> Validations { get; } = new();
                public bool Validate() => true;
            }
            public class IsNotNullOrEmptyRule<T> { }
            public class EmailRule { }
            public interface IAuthenticationService
            {
                Task<bool> LoginAsync(string userName, string password);
            }
            public class AsyncCommand : Command
            {
                public AsyncCommand(Func<Task> execute) : base(() => { }) { }
            }
            public static class NavigationService
            {
                public static Task NavigateToAsync<T>() => Task.CompletedTask;
            }
            """);
        File.WriteAllText(Path.Combine(mauiDir, "Services", "NavigationService.cs"), """
            using System.Threading.Tasks;
            namespace Test;
            public class NavigationService
            {
                public Task NavigateBackAsync() => Task.CompletedTask;
                public async Task PushAsync() { await Task.CompletedTask; }
            }
            """);

        try
        {
            var diagnostics = new List<MauiMigrationDiagnostic>();
            var vms = MauiViewModelAnalyzer.AnalyzeFile(
                Path.Combine(mauiDir, "ViewModels", "LoginViewModel.cs"),
                "ViewModels/LoginViewModel.cs",
                diagnostics);
            var login = Assert.Single(vms, v => v.ClassName == "LoginViewModel");
            var signIn = Assert.Single(login.Commands, c => c.MessageSymbol == "signIn");
            Assert.DoesNotContain(signIn.Operations, o => o is UnsupportedStatementOp);
            Assert.Contains(signIn.Operations, o => o is SetPropertyOp set && set.TargetKey == "isValid" && set.TalkDSLExpr.Contains("isValidEmail", StringComparison.Ordinal));
            Assert.Contains(signIn.Operations, o => o is ConditionalMutationOp);

            MauiMigrator.Migrate(mauiDir, outDir);
            var shared = File.ReadAllText(Directory.GetFiles(Path.Combine(outDir, "Shared"), "*.st")
                .First(f => !Path.GetFileName(f).Contains("Chrome", StringComparison.Ordinal) &&
                            !Path.GetFileName(f).Equals("Anim.st", StringComparison.Ordinal)));
            Assert.True(
                MauiResolvedGapStore.TryExtractMatchBranch(shared, "signIn", out var branch),
                "Shared is missing #signIn.");
            Assert.False(MauiResolvedGapStore.IsHollowTodoBranch(branch), branch);
            Assert.Contains("isValidEmail", branch, StringComparison.Ordinal);
            Assert.Contains("#mainView", shared, StringComparison.Ordinal);
            Assert.Contains("#stack", branch, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* temp */ }
        }
    }
}
