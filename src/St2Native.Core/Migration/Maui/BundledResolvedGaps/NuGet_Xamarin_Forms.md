# Migration gap — NuGet:Xamarin.Forms

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamarin.Forms
- **Message:** External NuGet package 'Xamarin.Forms' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

The UI framework that the migration replaces: XAML pages become `view:dispatch:` widget trees and view models become `update:model:`.

## Host / emitter notes

- Nothing to wire. Xamarin.Forms APIs that do not migrate surface as their own gaps at the call site.
- Subject must stay `NuGet:Xamarin.Forms` so `MatchesResolved` demotes the migrate diagnostic.
