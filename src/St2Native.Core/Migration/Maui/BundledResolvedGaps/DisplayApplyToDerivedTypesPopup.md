# Migration gap — DisplayApplyToDerivedTypesPopup

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/DisplayApplyToDerivedTypesPopup.md`
- **Message:** Local new ApplyToDerivedTypesPopup()
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayApplyToDerivedTypesPopup -> [
    model at: #status putImmutable: 'ApplyToDerivedTypesPopup requested (overlay stub)'
].
```

## Host / emitter notes

- Popup chrome is MVU `#status` until first-class Popup host.
