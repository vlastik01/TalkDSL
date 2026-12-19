# Migration gap — NuGet:System.ComponentModel.Annotations

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference System.ComponentModel.Annotations
- **Message:** External NuGet package 'System.ComponentModel.Annotations' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Data-annotation attributes for MVVM validation. TalkDSL validation lives in `update:model:` branches.

## Host / emitter notes

- No interop needed; port any validation rules as model checks in `update:model:`.
- Subject must stay `NuGet:System.ComponentModel.Annotations` so `MatchesResolved` demotes the migrate diagnostic.
