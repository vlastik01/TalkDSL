// Auto-generated SmallSharp Desktop Avalonia + CLR Runtime Host
using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace SmallSharp.Desktop;

public class SmalltalkDynamicObject : DynamicObject
{
    public virtual object? DoesNotUnderstand(string selector, object?[] args)
        => throw new MissingMethodException($"{GetType().Name} did not understand #{selector}");
}

public abstract class SmalltalkMVUAppBase : SmalltalkDynamicObject
{
    public virtual dynamic? Init() => new Dictionary<object, object?>();
    public virtual dynamic? UpdateModel(dynamic? msg, dynamic? model) => model;
    public virtual Control ViewDispatch(dynamic? model, Action<object?> dispatch) => new TextBlock { Text = "SmallSharp Desktop App" };
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var initialApp = args.Length > 0 ? args[0] : "CounterApp";
        AppBuilder.Configure(() => new DesktopHostApp(initialApp))
            .UsePlatformDetect()
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);
    }
}

public class DesktopHostApp : Application
{
    private readonly string _initialApp;
    public DesktopHostApp(string initialApp) => _initialApp = initialApp;
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Window
            {
                Title = "CounterMobileApp — Native Desktop Build (CounterApp)",
                Width = 860,
                Height = 620,
                Content = new TextBlock
                {
                    Text = "Extracted Native Project 'CounterMobileApp' running CounterApp on .NET CLR/JIT!",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 18
                }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
