# Migration gap — NuGet:CommunityToolkit.Maui

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference CommunityToolkit.Maui
- **Message:** External NuGet package 'CommunityToolkit.Maui' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Toolkit Behaviors/Effects used by typical samples are hoisted to declarative TalkDSL
(`onTap:`, `onSubmit:`, `selectAllOnFocus:`, `tintColor:`, `focusBorderColor:`, etc.).
No NuGet interop stub is required when those props cover the app.

```smalltalk
#callMaui -> [
    model at: #status putImmutable: 'CommunityToolkit.Maui APIs used here are declarative (onTap / onSubmit / selectAllOnFocus / focusBorderColor) — no NuGet interop.'
].
```

## Host / emitter notes

- Do not wire the full CommunityToolkit.Maui package; map Behaviors via `MauiInteractionHoister` / emitter.
- Subject must stay `NuGet:CommunityToolkit.Maui` so `MatchesResolved` demotes the migrate diagnostic.
