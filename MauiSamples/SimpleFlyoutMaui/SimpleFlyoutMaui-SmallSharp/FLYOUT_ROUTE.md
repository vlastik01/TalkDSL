# Flyout migration route — SimpleFlyoutMaui

- **Classified mode:** `Deterministic`
- **Final mode:** `Deterministic`
- **Promoted:** yes
- **SmalltalkParser + init/view:** passed
- **St2Native.Cli emission:** passed
- **dotnet build:** passed

## Why this mode

- standard-flyout: Standard FlyoutPage: Flyout and Detail are present, IsPresented binds to IsFlyoutOpen, menu selection is a property update, and every control is a built-in SmallSharp widget. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml)

## Original MAUI source

- XAML: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml`
- Code-behind: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml.cs`
- ViewModel: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/ViewModels/SimpleFlyoutViewModel.cs`
- Project: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui.csproj`

## Draft Smalltalk

- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp/Shared/SimpleFlyoutMaui.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp/Projects/Projects.st`

## Verification errors

_None._

Promoted=yes (final mode Deterministic): parsing, native emission, and `dotnet build` gates passed.

