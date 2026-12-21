# Migration gap — NuGet:System.Buffers

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference System.Buffers
- **Message:** External NuGet package 'System.Buffers' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`System.Buffers` is a BCL polyfill used by image/ML pipelines. TalkDSL hosts already run on a runtime that includes those types. No Shared API.

## Host / emitter notes

- Subject must stay `NuGet:System.Buffers`.
