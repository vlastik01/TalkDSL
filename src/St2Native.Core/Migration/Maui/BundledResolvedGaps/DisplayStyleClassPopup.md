# Migration gap — DisplayStyleClassPopup

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/DisplayStyleClassPopup.md`
- **Message:** Local new StyleClassPopup()
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayStyleClassPopup -> [
    model at: #status putImmutable: 'StyleClassPopup requested (overlay stub)'
].
```

## Host / emitter notes

- Dispatch from onTap:; surface result in #status.
