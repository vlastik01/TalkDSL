# Migration gap — NuGet:CommunityToolkit.Maui

- **Category:** `NuGet`
- **Source:** `BehaviorsEffectsMaui.csproj`
- **Message:** External NuGet package 'CommunityToolkit.Maui' is not automatically migrated.
- **Status:** Resolved (declarative EventToCommand / SelectAll / Effects — no package interop).

## Implemented Smalltalk

This sample only used CommunityToolkit for `EventToCommandBehavior` (Button.Clicked / Entry.Completed).
Those are already hoisted to `onTap:` / `onSubmit:` in `BehaviorsEffectsMauiApp`. Custom
`SelectAllOnFocusBehavior`, `TintBackgroundBehavior`, and `FocusBorderEffect` bake to
`selectAllOnFocus:`, `backgroundColor:` / `opacity:`, and `focusBorderColor:`.

No `#callMaui` / NuGet interop is required.

```smalltalk
"In update:model: — optional status note if a hollow #callMaui stub appears on remigrate."
#callMaui -> [
    model at: #status putImmutable: 'CommunityToolkit.Maui APIs used here are declarative (onTap / onSubmit / selectAllOnFocus / focusBorderColor) — no NuGet interop.'
].
```

## Host / emitter notes

- Prefer `MauiInteractionHoister` + declarative props over `talkdsl.interop.json` for Toolkit Behaviors.
- Remigrate demotes this NuGet gap via `BundledResolvedGaps/NuGet_CommunityToolkit_Maui.md`.
