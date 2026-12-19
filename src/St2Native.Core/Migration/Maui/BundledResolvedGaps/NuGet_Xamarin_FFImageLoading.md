# Migration gap — NuGet:Xamarin.FFImageLoading

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamarin.FFImageLoading
- **Message:** External NuGet package 'Xamarin.FFImageLoading' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Image loading and caching core used by `CachedImage`.

## Host / emitter notes

- `<CachedImage>` is migrated as `Image` (see the scanner's control aliases); the native hosts cache remote images themselves.
- Subject must stay `NuGet:Xamarin.FFImageLoading` so `MatchesResolved` demotes the migrate diagnostic.
