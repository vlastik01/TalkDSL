# Migration gap — NuGet:Microsoft.AppCenter.Analytics

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microsoft.AppCenter.Analytics
- **Message:** External NuGet package 'Microsoft.AppCenter.Analytics' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

App Center Analytics (service retired March 2025).

## Host / emitter notes

- Dropped. `TrackEvent` calls in view models are not migrated.
- Subject must stay `NuGet:Microsoft.AppCenter.Analytics` so `MatchesResolved` demotes the migrate diagnostic.
