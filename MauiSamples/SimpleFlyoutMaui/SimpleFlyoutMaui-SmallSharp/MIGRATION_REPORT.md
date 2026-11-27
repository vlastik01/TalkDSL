# SmallSharp MAUI Migration Report — SimpleFlyoutMaui

- **Source MAUI directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/`
- **Generated SmallSharp workspace:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp`
- **Entry MVU class:** `MigratedFlyoutApp`
- **Project manifest:** `SimpleFlyoutMauiProject`
- **Validation:** Passed (SmalltalkParser + init + view:dispatch:)
- **Flyout route:** `Deterministic` classified, `Deterministic` final, promoted: yes
- **Emission gate:** passed
- **dotnet build gate:** passed
- **Route audit:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp/FLYOUT_ROUTE.md`

## Flyout route

- standard-flyout: Standard FlyoutPage: Flyout and Detail are present, IsPresented binds to IsFlyoutOpen, menu selection is a property update, and every control is a built-in SmallSharp widget. (/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutPage.xaml)

## Summary

- Pages migrated: **1**
- State properties migrated: **3**
- Commands migrated: **5**
- Widgets mapped: **9**
- Diagnostics: **0** gap(s), **0** warning(s), **5** info
- Style catalog: **0** resource value(s), **0** style(s)
- Resources resolved: **0**, unresolved: **0**
- Interactions hoisted: **0**

## Styles & resources

_No StaticResource/DynamicResource lookups during this migrate._

## Migration Gaps (Manual Follow-up Required)

_None._

## Warnings (Simplified / Best-Effort Mappings)

_None._

## Info

- **[SimpleFlyoutPage]** (`SimpleFlyoutPage.xaml:2`): MAUI FlyoutPage lowered to SmallSharp Flyout (Children[0] = flyout, Children[1] = detail). IsPresented becomes #isFlyoutOpen. No FlyoutPageHandler or Microsoft.Maui dependency is emitted.
- **[SimpleFlyoutPage]** (`SimpleFlyoutPage.xaml`): Paired ContentPage 'SimpleFlyoutPage' with ViewModel 'SimpleFlyoutViewModel' (3 state properties, 4 commands).
- **[MauiStyleCatalog]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/`): Loaded 0 resource value(s) and 0 style(s) for MAUI visual parity.
- **[Validation]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp`): Verified MigratedFlyoutApp parses cleanly and evaluates init + view:dispatch: (a Flyout(children: 2)).
- **[St2Native]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp`): St2Native.Cli emission wrote Swift, Kotlin, C#, and C# desktop under Generated/SimpleFlyoutMaui.

## Next Steps

1. Open `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- "/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-SmallSharp"` to emit Swift, Kotlin, C#, and C# Desktop targets.
2. Review any **Migration Gaps** above and refine `update:model:` or `view:dispatch:` in `Shared/*.st`.
3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.
