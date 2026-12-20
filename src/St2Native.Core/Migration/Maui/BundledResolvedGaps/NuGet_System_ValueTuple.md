# Migration gap — NuGet:System.ValueTuple

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference System.ValueTuple
- **Message:** External NuGet package 'System.ValueTuple' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Part of the base class library on every TalkDSL C# target; the Smalltalk sources do not use tuples.

## Host / emitter notes

- No interop needed.
- Subject must stay `NuGet:System.ValueTuple` so `MatchesResolved` demotes the migrate diagnostic.
