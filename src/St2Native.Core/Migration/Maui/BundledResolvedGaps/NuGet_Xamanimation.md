# Migration gap — NuGet:Xamanimation

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Xamanimation
- **Message:** External NuGet package 'Xamanimation' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Storyboards / `AnimateCommand` triggers migrate to TalkDSL widget animations (`animationKey:` + `animate:` specs, `Cmd animate:`) where the hoister recognizes them; the rest is dropped without affecting state.

## Host / emitter notes

- Translation/fade storyboards on page load (e.g. calendar slide-in) are cosmetic and not replayed.
- Subject must stay `NuGet:Xamanimation` so `MatchesResolved` demotes the migrate diagnostic.
