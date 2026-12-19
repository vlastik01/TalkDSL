# Migration gap — NuGet:Microsoft.AppCenter.Distribute

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microsoft.AppCenter.Distribute
- **Message:** External NuGet package 'Microsoft.AppCenter.Distribute' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

App Center in-app updates (service retired March 2025).

## Host / emitter notes

- Dropped; distribute builds through the stores or TestFlight / Play testing tracks.
- Subject must stay `NuGet:Microsoft.AppCenter.Distribute` so `MatchesResolved` demotes the migrate diagnostic.
