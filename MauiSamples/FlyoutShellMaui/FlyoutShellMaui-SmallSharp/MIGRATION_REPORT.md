# SmallSharp MAUI Migration Report — FlyoutShellMaui

- **Source MAUI directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/`
- **Generated SmallSharp workspace:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp`
- **Entry MVU class:** `MigratedFlyoutApp`
- **Project manifest:** `FlyoutShellMauiProject`
- **Validation:** Passed (SmalltalkParser + init + view:dispatch:)
- **Flyout route:** `FlyoutAgent` classified, `FlyoutAgent` final, promoted: no
- **Emission gate:** passed
- **dotnet build gate:** passed
- **Route audit:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp/FLYOUT_ROUTE.md`

## Flyout route

- platform-call: Command 'SelectHomeCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:28)
- platform-call: Command 'SelectTasksCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:36)
- platform-call: Command 'SelectSettingsCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (ViewModels/FlyoutShellViewModel.cs:44)
- platform-call: Flyout chrome is reached through DependencyService or ApplyStatusBar. Platform behavior belongs in Platforms/iOS, Android, macOS, and Windows extension files plus smallsharp.interop.json. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/)
- maui-handler: Handler registration 'FlyoutPageHandler' is a custom MAUI handler. It is not copied into the SmallSharp module. (ConfigureMauiHandlers)
- maui-handler: ConfigureMauiHandlers registers a MAUI handler. The deterministic path does not copy handlers. (MauiProgram.cs)
- dependency-service: DependencyService needs a static smallsharp.interop.json mapping and platform extension files. (ViewModels/FlyoutShellViewModel.cs)
- custom-platform-file: Custom platform file is not part of the stock MAUI template. Port it to a .ios.st, .android.st, .macos.st, or .win.st extension. (Platforms/iOS/SceneDelegate.cs)
- custom-platform-file: Custom platform file is not part of the stock MAUI template. Port it to a .ios.st, .android.st, .macos.st, or .win.st extension. (Platforms/MacCatalyst/SceneDelegate.cs)

## Summary

- Pages migrated: **1**
- State properties migrated: **3**
- Commands migrated: **6**
- Widgets mapped: **14**
- Diagnostics: **0** gap(s), **1** warning(s), **8** info
- Style catalog: **0** resource value(s), **0** style(s)
- Resources resolved: **0**, unresolved: **0**
- Interactions hoisted: **0**

## Styles & resources

_No StaticResource/DynamicResource lookups during this migrate._

## Migration Gaps (Manual Follow-up Required)

_None._

## Warnings (Simplified / Best-Effort Mappings)

- **[Grid]** (`AppFlyoutPage.xaml:27`): MAUI <Grid> was flattened into nested VerticalStack/HorizontalStack rows for MVP. _Suggestion: Refine spacing/alignment in view:dispatch: if exact proportional columns are required._

## Info

- **[PlatformFiles]** (`Platforms/`): Found 13 platform-specific file(s) under Platforms/. SmallSharp generates native Swift/Kotlin/C# targets directly; port any custom native code into .ios.st/.android.st or smallsharp.interop.json.
- **[ConfigureMauiHandlers]** (`MauiProgram.cs`): Dropped MAUI handler registration 'FlyoutPageHandler'. The migrated module does not reference Microsoft.Maui or ConfigureMauiHandlers. _Suggestion: Flyout chrome is a static SmallSharp binding (SplitView / NavigationSplitView / ModalNavigationDrawer), not a MAUI handler._
- **[FlyoutChrome]** (`ViewModels/FlyoutShellViewModel.cs`): Moved platform status-bar calls out of DependencyService / MAUI handlers into FlyoutChrome platform extensions (.ios.st, .android.st, .macos.st, .win.st) and smallsharp.interop.json static templates.
- **[AppFlyoutPage]** (`AppFlyoutPage.xaml:2`): MAUI FlyoutPage lowered to SmallSharp Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted.
- **[AppFlyoutPage]** (`AppFlyoutPage.xaml`): Paired ContentPage 'AppFlyoutPage' with ViewModel 'FlyoutShellViewModel' (3 state properties, 5 commands).
- **[MauiStyleCatalog]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/`): Loaded 0 resource value(s) and 0 style(s) for MAUI visual parity.
- **[Validation]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp`): Verified MigratedFlyoutApp parses cleanly and evaluates init + view:dispatch: (a Flyout(children: 2)).
- **[St2Native]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp`): St2Native.Cli emission wrote Swift, Kotlin, C#, and C# desktop under Generated/FlyoutShellMaui.

## Next Steps

1. Open `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- "/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp"` to emit Swift, Kotlin, C#, and C# Desktop targets.
2. Review any **Migration Gaps** above and refine `update:model:` or `view:dispatch:` in `Shared/*.st`.
3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.
