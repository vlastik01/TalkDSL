# Migration gap — NuGet:Refit

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Refit
- **Message:** External NuGet package 'Refit' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Refit HTTP interfaces become MVU loads of in-app fake catalogs (or a later `Cmd` HTTP primitive). Pages seed `#products` / `#popularProducts` in `update:model:` instead of calling Refit.

## Host / emitter notes

- Subject must stay `NuGet:Refit`. I/O stays behind primitives when a live API is wired.
