# Migration gap — SaveFile

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/SaveFile.md`
- **Message:** ArePermissionsGranted gate
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
#permissionsGranted -> true.

"In update:model:"
#saveFile -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            ((model
                at: #status putImmutable: 'File is saved: ~/Documents/test.txt')
                at: #lastSavedPath putImmutable: '~/Documents/test.txt')
                at: #progress putImmutable: 1.0
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```

## Host / emitter notes

- Desktop Live assumes storage permission granted; show `#status` Label after save.
