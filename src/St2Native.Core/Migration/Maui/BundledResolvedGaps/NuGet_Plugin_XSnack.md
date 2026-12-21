# Migration gap — NuGet:Plugin.XSnack

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Plugin.XSnack
- **Message:** External NuGet package 'Plugin.XSnack' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Snackbars become `#status` text on the model (and optional alert chrome). Pages set `status` after login, cart, and settings actions.

```smalltalk
#featureNotAvailable -> [
    model at: #status putImmutable: 'This feature is not available in the demo app.'
].
```

## Host / emitter notes

- Subject must stay `NuGet:Plugin.XSnack`.
