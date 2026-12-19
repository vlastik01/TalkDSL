# Migration gap — NuGet:Rg.Plugins.Popup

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Rg.Plugins.Popup
- **Message:** External NuGet package 'Rg.Plugins.Popup' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`PopupPage` XAML roots migrate as pages and are presented through the TalkDSL modal page chrome.

## Host / emitter notes

- Entrance animations from `PopupPage.Animation` are not carried over.
- Subject must stay `NuGet:Rg.Plugins.Popup` so `MatchesResolved` demotes the migrate diagnostic.
