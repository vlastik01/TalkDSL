# SmallSharp MAUI Migration Report — FlyoutShellMaui

- **Source MAUI directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui`
- **Generated SmallSharp workspace:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp`
- **Entry MVU class:** `MigratedFlyoutApp`
- **Project manifest:** `FlyoutShellMauiProject`
- **Validation:** Passed (SmalltalkParser + init + view:dispatch:)

## Summary

- Pages migrated: **1**
- State properties migrated: **3**
- Commands migrated: **5**
- Widgets mapped: **10**
- Diagnostics: **0** gap(s), **0** warning(s), **5** info

## Migration Gaps (Manual Follow-up Required)

_None._

## Warnings (Simplified / Best-Effort Mappings)

_None._

## Info

- **[ConfigureMauiHandlers]** (`MauiProgram.cs`): Dropped MAUI handler registration 'FlyoutPageHandler'. The migrated module does not reference Microsoft.Maui or ConfigureMauiHandlers. _Suggestion: Flyout chrome is a static SmallSharp binding (SplitView / NavigationSplitView / ModalNavigationDrawer), not a MAUI handler._
- **[FlyoutChrome]** (`ViewModels/FlyoutShellViewModel.cs`): Moved platform status-bar calls out of DependencyService / MAUI handlers into FlyoutChrome platform extensions (.ios.st, .android.st, .macos.st, .win.st) and smallsharp.interop.json static templates.
- **[AppFlyoutPage]** (`AppFlyoutPage.xaml:2`): MAUI FlyoutPage lowered to SmallSharp Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted.
- **[AppFlyoutPage]** (`AppFlyoutPage.xaml`): Paired ContentPage 'AppFlyoutPage' with ViewModel 'FlyoutShellViewModel' (3 state properties, 5 commands).
- **[Validation]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp`): Verified MigratedFlyoutApp parses cleanly and evaluates init + view:dispatch: (a Flyout(children: 2)).

## Next Steps

1. Open `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- "/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/FlyoutShellMaui/FlyoutShellMaui-SmallSharp"` to emit Swift, Kotlin, C#, and C# Desktop targets.
2. Review any **Migration Gaps** above and refine `update:model:` or `view:dispatch:` in `Shared/*.st`.
3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.
