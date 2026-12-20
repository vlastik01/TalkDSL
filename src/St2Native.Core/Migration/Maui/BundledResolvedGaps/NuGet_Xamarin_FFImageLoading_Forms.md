# Migration gap — NuGet:Xamarin.FFImageLoading.Forms

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamarin.FFImageLoading.Forms
- **Message:** External NuGet package 'Xamarin.FFImageLoading.Forms' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Provides `<CachedImage>`, migrated as the built-in `Image` widget.

## Host / emitter notes

- Placeholder and cache-duration properties are not carried over.
- Subject must stay `NuGet:Xamarin.FFImageLoading.Forms` so `MatchesResolved` demotes the migrate diagnostic.
