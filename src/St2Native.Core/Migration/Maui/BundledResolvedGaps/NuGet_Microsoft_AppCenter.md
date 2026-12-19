# Migration gap — NuGet:Microsoft.AppCenter

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microsoft.AppCenter
- **Message:** External NuGet package 'Microsoft.AppCenter' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Visual Studio App Center was retired (March 2025); its SDK has no service to talk to.

## Host / emitter notes

- Dropped. Add analytics or crash reporting later as a typed primitive if the app needs it.
- Subject must stay `NuGet:Microsoft.AppCenter` so `MatchesResolved` demotes the migrate diagnostic.
