namespace St2Native.Core.Tests;

/// <summary>
/// Synthetic Xamarin.Forms MVVM solution used to test the Xamarin → MAUI migrator (a tool test, not an app test).
/// </summary>
internal static class XamarinFixture
{
    public const string AppName = "Contoso.Notes";

    private const string TinyPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    public static void WriteTo(string dir)
    {
        var shared = Path.Combine(dir, AppName);
        var android = Path.Combine(dir, AppName + ".Android");
        var ios = Path.Combine(dir, AppName + ".iOS");
        var uiTests = Path.Combine(dir, AppName + ".UITests");

        Write(dir, "Contoso.Notes.sln", "Microsoft Visual Studio Solution File, Format Version 12.00\n");

        Write(shared, "Contoso.Notes.csproj", """
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <ProduceReferenceAssembly>true</ProduceReferenceAssembly>
  </PropertyGroup>

  <ItemGroup>
    <None Remove="Fonts\OpenSans-Regular.ttf" />
    <EmbeddedResource Include="Fonts\OpenSans-Regular.ttf" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Xamarin.Forms" Version="5.0.0.2612" />
    <PackageReference Include="Xamarin.Essentials" Version="1.7.5" />
    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
    <PackageReference Include="Xamarin.CommunityToolkit" Version="2.0.6" />
  </ItemGroup>
</Project>
""");

        Write(shared, "App.xaml", """
<?xml version="1.0" encoding="utf-8" ?>
<Application xmlns="http://xamarin.com/schemas/2014/forms"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Contoso.Notes.App">
    <Application.Resources>
        <Color x:Key="Accent">#2196F3</Color>
    </Application.Resources>
</Application>
""");

        Write(shared, "App.xaml.cs", """
using Xamarin.Forms;
using Xamarin.Forms.Xaml;

[assembly: ExportFont("OpenSans-Regular.ttf", Alias = "OpenSans")]
[assembly: XamlCompilation(XamlCompilationOptions.Compile)]

namespace Contoso.Notes
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();

            // Navigation shell kept as in Xamarin.
            MainPage = new NavigationPage(new MainPage());
        }
    }
}
""");

        Write(shared, "MainPage.xaml", """
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Contoso.Notes.MainPage"
             Title="Notes">
    <StackLayout Padding="16" Spacing="12">
        <Label Text="{Binding Greeting}" FontFamily="OpenSans" FontSize="22" />
        <Entry Text="{Binding NewNote}" Placeholder="Write a note" />
        <Button Text="Add" Command="{Binding AddNoteCommand}" />
        <ListView ItemsSource="{Binding Notes}">
            <ListView.ItemTemplate>
                <DataTemplate>
                    <TextCell Text="{Binding Text}" />
                </DataTemplate>
            </ListView.ItemTemplate>
        </ListView>
    </StackLayout>
</ContentPage>
""");

        Write(shared, "MainPage.xaml.cs", """
using System;
using Contoso.Notes.ViewModels;
using Xamarin.Forms;

namespace Contoso.Notes
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();
            BindingContext = new MainViewModel();
            BackgroundColor = Color.White;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            Device.BeginInvokeOnMainThread(() => Title = "Notes");
        }
    }
}
""");

        Write(shared, "ViewModels/BaseViewModel.cs", """
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Contoso.Notes.ViewModels
{
    public class BaseViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value))
                return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            // Reflection on purpose: validate the property name like the Xamarin app did.
            if (GetType().GetProperty(propertyName) == null)
                return;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
""");

        Write(shared, "ViewModels/MainViewModel.cs", """
using System.Collections.ObjectModel;
using System.Windows.Input;
using Contoso.Notes.Models;
using Contoso.Notes.Services;
using Xamarin.Essentials;
using Xamarin.Forms;

namespace Contoso.Notes.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        private string _newNote;

        public MainViewModel()
        {
            Greeting = DependencyService.Get<IGreetingService>()?.Greet(Preferences.Get("user", "friend"));
            AddNoteCommand = new Command(AddNote, () => !string.IsNullOrWhiteSpace(NewNote));
        }

        public string Greeting { get; }

        public ObservableCollection<Note> Notes { get; } = new ObservableCollection<Note>();

        public string NewNote
        {
            get => _newNote;
            set
            {
                if (SetProperty(ref _newNote, value))
                    ((Command)AddNoteCommand).ChangeCanExecute();
            }
        }

        public ICommand AddNoteCommand { get; }

        private void AddNote()
        {
            Notes.Add(new Note { Text = NewNote });
            NewNote = string.Empty;
        }
    }
}
""");

        Write(shared, "Models/Note.cs", """
namespace Contoso.Notes.Models
{
    public class Note
    {
        public string Text { get; set; }
    }
}
""");

        Write(shared, "Services/IGreetingService.cs", """
namespace Contoso.Notes.Services
{
    public interface IGreetingService
    {
        string Greet(string name);
    }
}
""");

        WriteBytes(shared, "Fonts/OpenSans-Regular.ttf", [0x00, 0x01, 0x00, 0x00, 0x00, 0x0A, 0x00, 0x80]);

        Write(android, "Contoso.Notes.Android.csproj", """
<?xml version="1.0" encoding="utf-8"?>
<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <ProjectTypeGuids>{EFBA0AD7-5A72-4C68-AF49-83D382785DCF};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>
    <OutputType>Library</OutputType>
    <RootNamespace>Contoso.Notes.Droid</RootNamespace>
    <AssemblyName>Contoso.Notes.Android</AssemblyName>
    <AndroidApplication>True</AndroidApplication>
    <TargetFrameworkVersion>v11.0</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Xamarin.Forms" Version="5.0.0.2612" />
    <PackageReference Include="Xamarin.Essentials" Version="1.7.5" />
  </ItemGroup>
  <Import Project="$(MSBuildExtensionsPath)\Xamarin\Android\Xamarin.Android.CSharp.targets" />
</Project>
""");

        Write(android, "MainActivity.cs", """
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;

namespace Contoso.Notes.Droid
{
    [Activity(Label = "Contoso Notes", Icon = "@mipmap/icon", Theme = "@style/MainTheme", MainLauncher = true,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode)]
    public class MainActivity : global::Xamarin.Forms.Platform.Android.FormsAppCompatActivity
    {
        protected override void OnCreate(Bundle savedInstanceState)
        {
            TabLayoutResource = Resource.Layout.Tabbar;
            ToolbarResource = Resource.Layout.Toolbar;

            base.OnCreate(savedInstanceState);

            Xamarin.Essentials.Platform.Init(this, savedInstanceState);
            global::Xamarin.Forms.Forms.Init(this, savedInstanceState);
            LoadApplication(new App());
        }

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [GeneratedEnum] Permission[] grantResults)
        {
            Xamarin.Essentials.Platform.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        }
    }
}
""");

        Write(android, "Services/GreetingService.cs", """
using Contoso.Notes.Services;

[assembly: Xamarin.Forms.Dependency(typeof(Contoso.Notes.Droid.GreetingService))]

namespace Contoso.Notes.Droid
{
    public class GreetingService : IGreetingService
    {
        public string Greet(string name) => $"Hello from Android, {name}!";
    }
}
""");

        Write(android, "Renderers/RoundedEntryRenderer.cs", """
using Android.Content;
using Contoso.Notes.Droid;
using Xamarin.Forms;
using Xamarin.Forms.Platform.Android;

[assembly: ExportRenderer(typeof(Entry), typeof(RoundedEntryRenderer))]

namespace Contoso.Notes.Droid
{
    public class RoundedEntryRenderer : EntryRenderer
    {
        public RoundedEntryRenderer(Context context) : base(context)
        {
        }
    }
}
""");

        Write(android, "Properties/AndroidManifest.xml", """
<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android" android:versionCode="3" android:versionName="1.2" package="com.contoso.notes">
    <uses-sdk android:minSdkVersion="21" android:targetSdkVersion="30" />
    <application android:label="Contoso Notes" android:icon="@mipmap/icon"></application>
    <uses-permission android:name="android.permission.INTERNET" />
</manifest>
""");

        Write(android, "Properties/AssemblyInfo.cs", """
using System.Reflection;
using System.Runtime.InteropServices;
using Android.App;

[assembly: AssemblyTitle("Contoso.Notes.Android")]
[assembly: AssemblyDescription("")]
[assembly: AssemblyCompany("Contoso")]
[assembly: AssemblyProduct("Contoso.Notes.Android")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

[assembly: UsesPermission(Android.Manifest.Permission.AccessNetworkState)]
""");

        Write(android, "Resources/Resource.designer.cs", "// generated by Xamarin.Android\n");
        Write(android, "Resources/layout/Tabbar.axml", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<com.google.android.material.tabs.TabLayout xmlns:android=\"http://schemas.android.com/apk/res/android\" />\n");
        Write(android, "Resources/layout/Toolbar.axml", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<androidx.appcompat.widget.Toolbar xmlns:android=\"http://schemas.android.com/apk/res/android\" />\n");
        Write(android, "Resources/values/styles.xml", """
<?xml version="1.0" encoding="utf-8" ?>
<resources>
    <style name="MainTheme" parent="Theme.AppCompat.Light.DarkActionBar">
        <item name="colorPrimary">#2196F3</item>
    </style>
</resources>
""");
        WriteBytes(android, "Resources/mipmap-hdpi/icon.png", Convert.FromBase64String(TinyPngBase64));

        Write(ios, "Contoso.Notes.iOS.csproj", """
<?xml version="1.0" encoding="utf-8"?>
<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <ProjectTypeGuids>{FEACFBD2-3405-455C-9665-78FE426C6842};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>
    <OutputType>Exe</OutputType>
    <RootNamespace>Contoso.Notes.iOS</RootNamespace>
    <AssemblyName>Contoso.Notes.iOS</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Xamarin.Forms" Version="5.0.0.2612" />
    <PackageReference Include="Xamarin.Essentials" Version="1.7.5" />
  </ItemGroup>
  <Import Project="$(MSBuildExtensionsPath)\Xamarin\iOS\Xamarin.iOS.CSharp.targets" />
</Project>
""");

        Write(ios, "AppDelegate.cs", """
using Foundation;
using UIKit;

namespace Contoso.Notes.iOS
{
    [Register("AppDelegate")]
    public partial class AppDelegate : global::Xamarin.Forms.Platform.iOS.FormsApplicationDelegate
    {
        public override bool FinishedLaunching(UIApplication app, NSDictionary options)
        {
            global::Xamarin.Forms.Forms.Init();
            LoadApplication(new App());

            return base.FinishedLaunching(app, options);
        }
    }
}
""");

        Write(ios, "Main.cs", """
using UIKit;

namespace Contoso.Notes.iOS
{
    public class Application
    {
        static void Main(string[] args)
        {
            UIApplication.Main(args, null, typeof(AppDelegate));
        }
    }
}
""");

        Write(ios, "Services/GreetingService.cs", """
using Contoso.Notes.Services;
using Xamarin.Forms;

[assembly: Dependency(typeof(Contoso.Notes.iOS.GreetingService))]

namespace Contoso.Notes.iOS
{
    public class GreetingService : IGreetingService
    {
        public string Greet(string name) => $"Hello from iOS, {name}!";
    }
}
""");

        Write(ios, "Info.plist", """
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDisplayName</key>
    <string>Contoso Notes</string>
    <key>CFBundleIdentifier</key>
    <string>com.contoso.notes</string>
    <key>MinimumOSVersion</key>
    <string>10.0</string>
</dict>
</plist>
""");

        Write(uiTests, "Contoso.Notes.UITests.csproj", """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Xamarin.UITest" Version="4.1.0" />
  </ItemGroup>
</Project>
""");
    }

    private static void Write(string dir, string relative, string content)
    {
        var path = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static void WriteBytes(string dir, string relative, byte[] bytes)
    {
        var path = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
