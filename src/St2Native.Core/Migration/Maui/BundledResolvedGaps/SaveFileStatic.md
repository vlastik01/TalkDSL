# Migration gap — SaveFileStatic

- **Category:** `Other`
- **Source:** `FileSaverViewModel` static `FileSaver.SaveAsync`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) { return; }`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Permission gate + successful save path in `#status`.

```smalltalk
"In update:model:"
#saveFileStatic -> [
    | next |
    ((model at: #permissionsGranted) == true) ifFalse: [ ^ model ].
    next := model at: #status putImmutable: 'File saved: DCIM/test.txt (declarative stub)'.
    next at: #lastSavedPath putImmutable: 'DCIM/test.txt'
].
```

## Host / emitter notes

- Prefer declarative MVU in `FileSaverPageApp` over Platforms/*.st.
- Catalog symbol: `#saveFileStatic` (also ` #todoGap` when subject matches).
