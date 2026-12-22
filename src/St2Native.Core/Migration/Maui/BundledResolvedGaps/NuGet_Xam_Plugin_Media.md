# Migration gap — NuGet:Xam.Plugin.Media

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xam.Plugin.Media
- **Message:** External NuGet package 'Xam.Plugin.Media' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Photo capture uses TalkDSL `CameraView` (`isPreviewing:` / `captureSeq:`). Gallery picks can use Button `pickMedia: #image`. The Xamarin Media plugin is not linked.

## Host / emitter notes

- Subject must stay `NuGet:Xam.Plugin.Media`.
