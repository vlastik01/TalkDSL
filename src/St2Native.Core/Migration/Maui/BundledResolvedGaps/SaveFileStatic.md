# Migration gap — SaveFileStatic

- **Category:** `Other`
- **Source:** `FileSaverViewModel` static `FileSaver.SaveAsync`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) { return; }`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#saveFileStatic -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            ((model
                at: #status putImmutable: 'File is saved: DCIM/test.txt')
                at: #lastSavedPath putImmutable: 'DCIM/test.txt')
                at: #progress putImmutable: 1.0
        ]
        ifFalse: [ model ]
].
```

## Host / emitter notes

- Prefer declarative MVU in `FileSaverPageApp` over Platforms/*.st.
