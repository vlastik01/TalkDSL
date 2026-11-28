# SmallSharp MAUI Migration Report — BehaviorsEffectsMaui

- **Source MAUI directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui`
- **Generated SmallSharp workspace:** `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp`
- **Entry MVU class:** `BehaviorsEffectsMauiApp`
- **Project manifest:** `BehaviorsEffectsMauiProject`
- **Validation:** Passed (SmalltalkParser + init + view:dispatch:)

## Summary

- Pages migrated: **1**
- State properties migrated: **5**
- Commands migrated: **4**
- Widgets mapped: **19**
- Diagnostics: **1** gap(s), **0** warning(s), **5** info
- Style catalog: **5** resource value(s), **2** style(s)
- Resources resolved: **6**, unresolved: **0**
- Interactions hoisted: **6**

## Styles & resources

- Resolved `TitleLabelStyle`
- Resolved `PrimaryText`
- Resolved `PrimaryAccent`
- Resolved `SectionLabelStyle`
- Resolved `TintSurface`
- Resolved `EffectBorder`

## Behaviors / Effects / VSM / Triggers (hoisted to ViewModel)

- **[Behavior]** `EventToCommandBehavior` on `<Button>` → #incrementTap (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:51`): EventToCommand (Clicked) → #incrementTap via onTap.
- **[Behavior]** `EventToCommandBehavior` on `<Entry>` → #submitEmail (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:65`): EventToCommand (Completed) → #submitEmail via onSubmit.
- **[Behavior]** `SelectAllOnFocusBehavior` on `<Entry>` → (inline) (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:77`): SelectAllOnFocusBehavior → TextField selectAllOnFocus: true (platform selection APIs optional).
- **[Behavior]** `TintBackgroundBehavior` on `<Border>` → (inline) (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:88`): Baked visual setters from TintBackgroundBehavior onto Border.
- **[Effect]** `FocusBorderEffect` on `<Entry>` → (inline) (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:102`): FocusBorderEffect → TextField focusBorderColor: (idle borderColor: stays separate).
- **[Behavior]** `EventToCommandBehavior` on `<Button>` → #toggleHighlight (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/MainPage.xaml:113`): EventToCommand (Clicked) → #toggleHighlight via onTap.

## Migration Gaps (Manual Follow-up Required)

Per-gap files: `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp/MigrationGaps`

### [NuGet:CommunityToolkit.Maui] (`BehaviorsEffectsMaui.csproj`)

External NuGet package 'CommunityToolkit.Maui' is not automatically migrated.
_Expose needed APIs via smallsharp.interop.json / CSharpNativeAotLib or port to SmallSharp._

**Category:** `NuGet`

**Suggested Smalltalk**

```smalltalk
"External package CommunityToolkit.Maui — call via Cmd/Task after interop wiring."
#callMaui -> [
    "TODO: dispatch after native/interop returns"
    model at: #status putImmutable: 'CommunityToolkit.Maui not wired yet.'
].
```

**Host / emitter notes**

Package 'CommunityToolkit.Maui' is not migrated. Port needed APIs into smallsharp.interop.json / CSharpNativeAotLib, then call them from update: via Cmd/Task.

**Interop / Platforms sketch**

```
{
  "nativeLibraries": [
    {
      "id": "CommunityToolkit.Maui",
      "note": "Expose only the APIs this app needs via CSharpNativeAotLib or Platforms/*.st"
    }
  ]
}
```

**Agent prompt**

```
SmallSharp MAUI migration gap (NuGet).
Source: BehaviorsEffectsMaui.csproj
MAUI type: CommunityToolkit.Maui on <App>
Suggested message: #callMaui
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.
```

## Warnings (Simplified / Best-Effort Mappings)

_None._

## Info

- **[PlatformFiles]** (`Platforms/`): Found 16 platform-specific file(s) under Platforms/. SmallSharp generates native Swift/Kotlin/C# targets directly; port any custom native code into .ios.st/.android.st or smallsharp.interop.json.
- **[MainPage]** (`MainPage.xaml`): Paired ContentPage 'MainPage' with ViewModel 'MainViewModel' (5 state properties, 4 commands).
- **[MauiStyleCatalog]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui`): Loaded 5 resource value(s) and 2 style(s) for MAUI visual parity.
- **[MauiInteractionHoister]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui`): Hoisted 6 Behavior/Effect/VSM/Trigger/gesture attachment(s) into ViewModel state/commands.
- **[Validation]** (`/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp`): Verified BehaviorsEffectsMauiApp parses cleanly and evaluates init + view:dispatch: (a ScrollView(children: 1)).

## Next Steps

1. Open `/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- "/Users/vlastik01/FabulousProjects/SmallSharp-complete/MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp"` to emit Swift, Kotlin, C#, and C# Desktop targets.
2. Review **Migration Gaps** (and `MigrationGaps/*.md`) — copy Suggested Smalltalk into `Shared/*.st`, or paste the Agent prompt into Cursor.
3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.
