# Migration gap — NuGet:Plugin.Permissions

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Plugin.Permissions
- **Message:** External NuGet package 'Plugin.Permissions' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Camera / storage permission prompts are host work. Live `CameraView` asks macOS for Camera on first preview. The page still starts the preview from MVU (`isPreviewing: true`).

## Host / emitter notes

- Subject must stay `NuGet:Plugin.Permissions` so `MatchesResolved` demotes the migrate diagnostic.
- Nothing to wire in Shared unless a page needs an explicit permission message.
