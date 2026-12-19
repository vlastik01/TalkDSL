# Migration gap — NuGet:Xamarin.Forms.Maps

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamarin.Forms.Maps
- **Message:** External NuGet package 'Xamarin.Forms.Maps' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`Map` and app subclasses (e.g. `CustomMap`) migrate to a `WebView` showing an OpenStreetMap embed centered on the first bound pin (`mapUrlFor:` helper; world view when there are no pins). No Google Maps / MapKit SDK or API key is required.

## Host / emitter notes

- Only the first pin gets a marker; pin taps and `SelectedPin` are not wired.
- A native map widget would need a new TalkDSL widget across all emitters.
- Subject must stay `NuGet:Xamarin.Forms.Maps` so `MatchesResolved` demotes the migrate diagnostic.
