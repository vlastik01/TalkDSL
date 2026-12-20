# Migration gap — NuGet:Microsoft.AppCenter.Crashes

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microsoft.AppCenter.Crashes
- **Message:** External NuGet package 'Microsoft.AppCenter.Crashes' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

App Center Crashes (service retired March 2025).

## Host / emitter notes

- Dropped. Native crash reporting is the host platform's concern, not the TalkDSL module's.
- Subject must stay `NuGet:Microsoft.AppCenter.Crashes` so `MatchesResolved` demotes the migrate diagnostic.
