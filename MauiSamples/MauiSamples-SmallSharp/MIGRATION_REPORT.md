# SmallSharp MAUI Migration Report — FlyoutShellMaui

- **Source MAUI directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/`
- **Generated SmallSharp workspace:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp`
- **Entry MVU class:** `FlyoutShellMauiApp`
- **Project manifest:** `FlyoutShellMauiProject`
- **Validation:** Passed (SmalltalkParser + init + view:dispatch:)
- **Flyout route:** `FlyoutAgent` classified, `FlyoutAgent` final, promoted: no
- **Emission gate:** passed
- **dotnet build gate:** passed
- **Route audit:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp/FLYOUT_ROUTE.md`

## Flyout route

- multiple-flyouts: The project has 2 FlyoutPage roots. The deterministic migrator emits one MigratedFlyoutApp. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/)
- platform-call: Command 'SelectHomeCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:28)
- platform-call: Command 'SelectTasksCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:36)
- platform-call: Command 'SelectSettingsCommand' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs:44)
- platform-call: Flyout chrome is reached through DependencyService or ApplyStatusBar. Platform behavior belongs in Platforms/iOS, Android, macOS, and Windows extension files plus smallsharp.interop.json. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/)
- maui-handler: Handler registration 'FlyoutPageHandler' is a custom MAUI handler. It is not copied into the SmallSharp module. (ConfigureMauiHandlers)
- maui-handler: ConfigureMauiHandlers registers a MAUI handler. The deterministic path does not copy handlers. (FlyoutShellMaui/MauiProgram.cs)
- dependency-service: DependencyService needs a static smallsharp.interop.json mapping and platform extension files. (FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs)

## Summary

- Pages migrated: **3**
- State properties migrated: **14**
- Commands migrated: **18**
- Widgets mapped: **46**
- Diagnostics: **0** gap(s), **1** warning(s), **11** info
- Style catalog: **3** resource value(s), **2** style(s)
- Resources resolved: **4**, unresolved: **0**
- Interactions hoisted: **3**

## Styles & resources

- Resolved `TitleLabelStyle`
- Resolved `PrimaryText`
- Resolved `CardSurface`
- Resolved `PrimaryAccent`

## Behaviors / Effects / VSM / Triggers (hoisted to ViewModel)

- **[Gesture]** `TapGestureRecognizer` on `<Label>` → #fetchQuote (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/TaskCounterMaui/MainPage.xaml:70`): TapGestureRecognizer → #fetchQuote.
- **[Behavior]** `EventToCommandBehavior` on `<Label>` → #increment (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/TaskCounterMaui/MainPage.xaml:78`): EventToCommand (Tapped) → #increment via onTap.
- **[VisualState]** `VisualStateManager` on `<Button>` → #setStatefulButtonState (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/TaskCounterMaui/MainPage.xaml:83`): VisualStateManager → model #statefulButtonState with 2 state(s).

## Migration Gaps (Manual Follow-up Required)

_None._

## Warnings (Simplified / Best-Effort Mappings)

- **[Grid]** (`FlyoutShellMaui/AppFlyoutPage.xaml:27`): MAUI <Grid> was flattened into nested VerticalStack/HorizontalStack rows for MVP. _Suggestion: Refine spacing/alignment in view:dispatch: if exact proportional columns are required._

## Info

- **[ConfigureMauiHandlers]** (`FlyoutShellMaui/MauiProgram.cs`): Dropped MAUI handler registration 'FlyoutPageHandler'. The migrated module does not reference Microsoft.Maui or ConfigureMauiHandlers. _Suggestion: Flyout chrome is a static SmallSharp binding (SplitView / NavigationSplitView / ModalNavigationDrawer), not a MAUI handler._
- **[FlyoutChrome]** (`FlyoutShellMaui/ViewModels/FlyoutShellViewModel.cs`): Moved platform status-bar calls out of DependencyService / MAUI handlers into FlyoutChrome platform extensions (.ios.st, .android.st, .macos.st, .win.st) and smallsharp.interop.json static templates.
- **[AppFlyoutPage]** (`FlyoutShellMaui/AppFlyoutPage.xaml:2`): MAUI FlyoutPage lowered to SmallSharp Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted.
- **[SimpleFlyoutPage]** (`SimpleFlyoutMaui/SimpleFlyoutPage.xaml:2`): MAUI FlyoutPage lowered to SmallSharp Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted.
- **[AppFlyoutPage]** (`FlyoutShellMaui/AppFlyoutPage.xaml`): Paired ContentPage 'AppFlyoutPage' with ViewModel 'FlyoutShellViewModel' (3 state properties, 5 commands).
- **[SimpleFlyoutPage]** (`SimpleFlyoutMaui/SimpleFlyoutPage.xaml`): Paired ContentPage 'SimpleFlyoutPage' with ViewModel 'SimpleFlyoutViewModel' (3 state properties, 4 commands).
- **[MainPage]** (`TaskCounterMaui/MainPage.xaml`): Paired ContentPage 'MainPage' with ViewModel 'MainViewModel' (7 state properties, 6 commands).
- **[MauiStyleCatalog]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/`): Loaded 3 resource value(s) and 2 style(s) for MAUI visual parity.
- **[MauiInteractionHoister]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/`): Hoisted 3 Behavior/Effect/VSM/Trigger/gesture attachment(s) into ViewModel state/commands.
- **[Validation]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp`): Verified FlyoutShellMauiApp parses cleanly and evaluates init + view:dispatch: (a ScrollView(children: 1)).
- **[St2Native]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp`): St2Native.Cli emission wrote Swift, Kotlin, C#, and C# desktop under Generated/FlyoutShellMaui.

## Next Steps

1. Open `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- "/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/MauiSamples-SmallSharp"` to emit Swift, Kotlin, C#, and C# Desktop targets.
2. Review any **Migration Gaps** above and refine `update:model:` or `view:dispatch:` in `Shared/*.st`.
3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.
