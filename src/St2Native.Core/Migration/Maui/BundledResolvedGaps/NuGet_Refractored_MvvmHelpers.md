# Migration gap — NuGet:Refractored.MvvmHelpers

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Refractored.MvvmHelpers
- **Message:** External NuGet package 'Refractored.MvvmHelpers' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

MVVM base classes (`BaseViewModel`, `ObservableRangeCollection`, commands). The migrator already turns view-model properties into model keys and commands into `Msg` symbols.

## Host / emitter notes

- No interop needed.
- Subject must stay `NuGet:Refractored.MvvmHelpers` so `MatchesResolved` demotes the migrate diagnostic.
