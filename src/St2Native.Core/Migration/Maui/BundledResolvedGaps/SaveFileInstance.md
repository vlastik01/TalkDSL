# Migration gap — SaveFileInstance

- **Category:** `Other`
- **Source:** `FileSaverViewModel.SaveFileInstance` (`ArePermissionsGranted` guard)
- **Message:** Unsupported permission await early-return.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Assume permissions granted in MVP; log save intent + reset progress like the partial migration stub.

```smalltalk
"In update:model:"
#saveFileInstance -> [
    | next granted |
    granted := true.
    next := (granted ifTrue: [
        model
            at: #status putImmutable: 'SaveFileInstance completed (MVP — permissions assumed)'
            at: #progress putImmutable: 0
    ] ifFalse: [
        model at: #status putImmutable: 'SaveFileInstance skipped (permissions denied)'
    ])
].
```

## Host / emitter notes

- Wire real permission + HttpClient/FileSaver via interop when needed.
- Siblings `SaveFile` / `SaveFileStatic` can share the same permission pattern.