# Migration gap — NuGet:Xamarin.Essentials

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamarin.Essentials
- **Message:** External NuGet package 'Xamarin.Essentials' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Essentials APIs map to TalkDSL primitives where one exists: `Launcher.OpenAsync` / `Device.OpenUri` → `Launcher openUrl:`, `DeviceDisplay` → `Screen width` / `height`, `TextToSpeech` → `TextToSpeech speak:`. `Preferences` values become model keys with their defaults.

## Host / emitter notes

- Geolocation, Connectivity, SecureStorage and Preferences persistence across launches have no primitive yet; the migrated model uses defaults.
- Subject must stay `NuGet:Xamarin.Essentials` so `MatchesResolved` demotes the migrate diagnostic.
