# Migration gap — NuGet:Splat

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Splat
- **Message:** External NuGet package 'Splat' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Nothing to port. Splat's service locator (`Locator.Current`) and logging (`IEnableLogger`) are replaced by TalkDSL's structure: services are typed AppIr primitives called from `update:model:`, and diagnostics go to `#status` / the dev inspector. No runtime package is linked.

## Host / emitter notes

- Usually a transitive dependency of Acr.UserDialogs or ReactiveUI; it disappears along with them.
- Splat's bitmap helpers (`IBitmap`, `BitmapLoader`) map to `Image source:` with a bundled asset name or URL.
- Subject must stay `NuGet:Splat` so `MatchesResolved` demotes the migrate diagnostic.
