# Migration gap — NuGet:CSharp.OperationResult

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference CSharp.OperationResult
- **Message:** External NuGet package 'CSharp.OperationResult' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`OperationResult` success/error becomes a boolean or `#status` on the model. No package reference.

## Host / emitter notes

- Subject must stay `NuGet:CSharp.OperationResult`.
