# Migration gap — NuGet:CarouselView.FormsPlugin

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference CarouselView.FormsPlugin
- **Message:** External NuGet package 'CarouselView.FormsPlugin' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Provides `<CarouselViewControl>`, migrated as the built-in `CarouselView` mapping.

## Host / emitter notes

- Plugin-specific properties (indicator styling, `ShowArrows`) are not carried over.
- Subject must stay `NuGet:CarouselView.FormsPlugin` so `MatchesResolved` demotes the migrate diagnostic.
