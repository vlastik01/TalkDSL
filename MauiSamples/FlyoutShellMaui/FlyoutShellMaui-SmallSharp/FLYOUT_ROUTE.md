# Flyout migration route — FlyoutShellMaui

- **Classified mode:** `FlyoutAgent`
- **Final mode:** `FlyoutAgent`
- **Promoted:** no
- **SmalltalkParser + init/view:** passed
- **St2Native.Cli emission:** passed
- **dotnet build:** passed

## Why this mode

- platform-call: Command 'SelectHomeCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:28)
- platform-call: Command 'SelectTasksCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:36)
- platform-call: Command 'SelectSettingsCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:44)
- platform-call: Flyout chrome is reached through DependencyService or ApplyStatusBar. Platform behavior belongs in Platforms/iOS, Android, macOS, and Windows extension files plus smallsharp.interop.json. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/)
- maui-handler: Handler registration 'FlyoutPageHandler' is a custom MAUI handler. It is not copied into the SmallSharp module. (ConfigureMauiHandlers)
- maui-handler: ConfigureMauiHandlers registers a MAUI handler. The deterministic path does not copy handlers. (MauiProgram.cs)
- dependency-service: DependencyService needs a static smallsharp.interop.json mapping and platform extension files. (ViewModels/FlyoutShellViewModel.cs)
- custom-platform-file: Custom platform file is not part of the stock MAUI template. Port it to a .ios.st, .android.st, .macos.st, or .win.st extension. (Platforms/iOS/SceneDelegate.cs)
- custom-platform-file: Custom platform file is not part of the stock MAUI template. Port it to a .ios.st, .android.st, .macos.st, or .win.st extension. (Platforms/MacCatalyst/SceneDelegate.cs)

## Original MAUI source

- XAML: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/AppFlyoutPage.xaml`
- Code-behind: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/AppFlyoutPage.xaml.cs`
- ViewModel: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs`
- Project: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui.csproj`

## Draft Smalltalk

- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Shared/FlyoutShellMaui.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Projects/Projects.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Platforms/iOS/FlyoutChrome.ios.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Platforms/Android/FlyoutChrome.android.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Platforms/macOS/FlyoutChrome.macos.st`
- `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/Platforms/Windows/FlyoutChrome.win.st`

## Verification errors

_None._

Promoted=no. The Flyout Migration Agent should edit `Shared/*.st` so `update:model:` stays immutable, `view:dispatch:` stays a `Flyout` cascade (`flyout:` = Children[0], `detail:` = Children[1], `; yourself`), and platform calls live in `Platforms/*` plus `smallsharp.interop.json`.

