# Migration gap — SaveFile

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/SaveFile.md`
- **Message:** ArePermissionsGranted gate
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#saveFile -> [
    (model at: #permissionsGranted) == true
        ifTrue: [ model at: #status putImmutable: 'File saved (MVU stub path)' ]
        ifFalse: [ model at: #status putImmutable: 'Permission not granted — save aborted' ]
].
```

## Host / emitter notes

- Early-return on #permissionsGranted false.
