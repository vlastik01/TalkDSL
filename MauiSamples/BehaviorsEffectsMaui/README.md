# BehaviorsEffectsMaui

MAUI sample that exercises **Behaviors** and **Effects** in XAML so SmallSharp migration can lower them into MVU.

| # | Feature | Migration result |
|---|---------|------------------|
| 1 | `EventToCommandBehavior` Clicked on Button | `onTap` → `#incrementTap` |
| 2 | `EventToCommandBehavior` Completed on Entry | `onSubmit` → `#submitEmail` |
| 3 | Custom `SelectAllOnFocusBehavior` | `selectAllOnFocus: true` on TextField |
| 4 | Custom `TintBackgroundBehavior` | Bake `backgroundColor` / `opacity` onto Card |
| 5 | `FocusBorderEffect` RoutingEffect | Bake `focusBorderColor:` (idle uses `borderColor:`) |
| 6 | `EventToCommandBehavior` Clicked on Button | `onTap` → `#toggleHighlight` |

Migrate:

```bash
dotnet run --project src/St2Native.Cli -- migrate-maui MauiSamples/BehaviorsEffectsMaui \
  MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-SmallSharp
```

Open `BehaviorsEffectsMaui-SmallSharp` in Smalltalk Browser → **Run Desktop App** to exercise:
- `#incrementTap` / `#toggleHighlight` (EventToCommand → `onTap`)
- `#submitEmail` (Completed → `onSubmit` / Enter)
- `selectAllOnFocus: true` (SelectAllOnFocusBehavior)
- tint `backgroundColor` (TintBackgroundBehavior bake)
- `focusBorderColor:` (FocusBorderEffect bake; `borderColor:` = unfocused)

Unmigrated Behaviors/Effects/NuGet/Platform pieces emit **Migration Gaps** with copy-paste Smalltalk under `MigrationGaps/*.md` (also in `MIGRATION_REPORT.md`). In SmalltalkBrowser open the **Migration Gaps** tab to Copy Smalltalk / Copy agent prompt.
