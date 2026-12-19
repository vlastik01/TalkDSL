using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class XamarinFormsIntentMigrationTests
{
    private const string SampleXaml = """
        <?xml version="1.0" encoding="utf-8" ?>
        <ContentPage xmlns="http://xamarin.com/schemas/2014/forms"
                     xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                     xmlns:extensions="clr-namespace:Test.MarkupExtensions"
                     x:Class="Test.LoginView">
            <ContentPage.Resources>
                <StyleSheet Source="Styles/LoginView.css"/>
            </ContentPage.Resources>
            <FlexLayout StyleClass="form">
                <Image Source="logo_splash" />
                <Label Text="{extensions:Translate Hello}"
                       Margin="{OnPlatform Android='5, 0, 0, 0' iOS='0, 8, 0, 0'}" />
                <Label Text="{extensions:Translate Hello, StringFormat='{0}:'}" />
            </FlexLayout>
        </ContentPage>
        """;

    private const string SampleCss = """
        .form {
            flex-direction: column;
            margin: 38 38 60 38;
        }
        """;

    private static string Resx(string name, string value) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <data name="{name}" xml:space="preserve"><value>{value}</value></data>
        </root>
        """;

    [Fact]
    public void Translate_OnPlatform_and_css_migrate_as_intent()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-xfintent-" + Guid.NewGuid().ToString("N"));
        var shared = Path.Combine(dir, "App");
        var outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(Path.Combine(shared, "Views", "Styles"));
        Directory.CreateDirectory(Path.Combine(dir, "App.Android", "Resources", "drawable"));
        try
        {
            File.WriteAllText(Path.Combine(shared, "Views", "LoginView.xaml"), SampleXaml);
            File.WriteAllText(Path.Combine(shared, "Views", "Styles", "LoginView.css"), SampleCss);
            File.WriteAllText(Path.Combine(shared, "Resources.resx"), Resx("Hello", "Hello"));
            File.WriteAllText(Path.Combine(shared, "Resources.es.resx"), Resx("Hello", "Hola"));
            File.WriteAllText(Path.Combine(shared, "App.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
                </Project>
                """);
            File.WriteAllBytes(Path.Combine(dir, "App.Android", "Resources", "drawable", "logo_splash.png"), [0x89, 0x50, 0x4E, 0x47]);

            var result = MauiMigrator.Migrate(shared, outDir);
            var st = File.ReadAllText(result.GeneratedFiles.First(f =>
                f.EndsWith(".st", StringComparison.OrdinalIgnoreCase) && f.Contains("Shared", StringComparison.Ordinal)));

            Assert.Contains("VerticalStack new", st);
            Assert.Contains("margin: '38,38,38,60'", st);
            Assert.Contains("text: (LocalizedStrings localized: #Hello)", st);
            Assert.Contains("text: ((LocalizedStrings localized: #Hello) , ':')", st);
            Assert.Contains("SmalltalkObject subclass: #LocalizedStrings", st);
            Assert.Contains("(found isNil and: [ lang = 'es' ]) ifTrue: [ found := self cultureEs at: key ]", st);
            Assert.Contains("#Hello -> 'Hola'", st);
            Assert.Contains("margin: ((('' currentPlatform) = 'ios') ifTrue: [ '0, 8, 0, 0' ] ifFalse: [ '5, 0, 0, 0' ])", st);
            Assert.Contains("source: 'logo_splash.png'", st);
            Assert.True(File.Exists(Path.Combine(outDir, "Assets", "logo_splash.png")));
            Assert.DoesNotContain("Translate", st.Replace("LocalizedStrings", ""));
            Assert.DoesNotContain("\uE000", st);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
