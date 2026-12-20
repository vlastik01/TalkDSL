# Migration gap — NuGet:Autofac

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Autofac
- **Message:** External NuGet package 'Autofac' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Dependency injection container for view models and services. MVU has no view-model graph to compose: state is the model dictionary and effects go through primitives.

## Host / emitter notes

- No interop needed. Services become typed AppIr primitives invoked from `update:model:`.
- Subject must stay `NuGet:Autofac` so `MatchesResolved` demotes the migrate diagnostic.
