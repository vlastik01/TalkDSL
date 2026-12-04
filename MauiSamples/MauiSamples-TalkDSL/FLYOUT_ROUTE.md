# Flyout migration route — FlyoutShellMaui

- **Classified mode:** `FlyoutAgent`
- **Final mode:** `FlyoutAgent`
- **Promoted:** no
- **SmalltalkParser + init/view:** passed
- **St2Native.Cli emission:** passed
- **dotnet build:** passed

## Why this mode

- multiple-flyouts: The project has 2 FlyoutPage roots. The deterministic migrator emits one MigratedFlyoutApp. (/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/)
- platform-call: Command 'SelectHomeCommand' calls platform chrome. That needs Platforms/*.st and talkdsl.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:28)
- platform-call: Command 'SelectTasksCommand' calls platform chrome. That needs Platforms/*.st and talkdsl.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:36)
- platform-call: Command 'SelectSettingsCommand' calls platform chrome. That needs Platforms/*.st and talkdsl.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:44)
- platform-call: Flyout chrome is reached through DependencyService or ApplyStatusBar. Platform behavior belongs in Platforms/iOS, Android, macOS, and Windows extension files plus talkdsl.interop.json. (/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/)
- maui-handler: Handler registration 'FlyoutPageHandler' is a custom MAUI handler. It is not copied into the TalkDSL module. (ConfigureMauiHandlers)
- maui-handler: ConfigureMauiHandlers registers a MAUI handler. The deterministic path does not copy handlers. (FlyoutShellMaui/MauiProgram.cs)
- dependency-service: DependencyService needs a static talkdsl.interop.json mapping and platform extension files. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs)

## Original MAUI source

- XAML: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/FlyoutShellMaui/AppFlyoutPage.xaml`
- Code-behind: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/FlyoutShellMaui/AppFlyoutPage.xaml.cs`
- ViewModel: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs`
- XAML: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml`
- Code-behind: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml.cs`
- ViewModel: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/SimpleFlyoutMaui/ViewModels/SimpleFlyoutViewModel.cs`
- Project: `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui.csproj`

## Draft Smalltalk

- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Shared/FlyoutShellMaui.st`
- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Projects/Projects.st`
- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Platforms/iOS/FlyoutChrome.ios.st`
- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Platforms/Android/FlyoutChrome.android.st`
- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Platforms/macOS/FlyoutChrome.macos.st`
- `/Users/vlastik01/FabulousProjects/TalkDSL-complete/MauiSamples/MauiSamples-TalkDSL/Platforms/Windows/FlyoutChrome.win.st`

## Verification errors

_None._

Promoted=no. The Flyout Migration Agent should edit `Shared/*.st` so `update:model:` stays immutable, `view:dispatch:` stays a `Flyout` cascade (`flyout:` = Children[0], `detail:` = Children[1], `; yourself`), and platform calls live in `Platforms/*` plus `talkdsl.interop.json`.

