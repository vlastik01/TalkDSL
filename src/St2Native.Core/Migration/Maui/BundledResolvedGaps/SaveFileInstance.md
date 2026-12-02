# Migration gap — SaveFileInstance

- **Category:** `Other`
- **Source:** `FileSaverViewModel.SaveFileInstance` (`ArePermissionsGranted` guard)
- **Message:** Unsupported permission await early-return.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#saveFileInstance -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            ((model
                at: #status putImmutable: 'File is saved: ~/Downloads/toolkit.txt')
                at: #lastSavedPath putImmutable: '~/Downloads/toolkit.txt')
                at: #progress putImmutable: 1.0
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```

## Host / emitter notes

- Desktop Live assumes `#permissionsGranted -> true`; show `#status` after tap.
