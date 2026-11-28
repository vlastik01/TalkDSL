# Migration gap — ToggleGridState

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/ToggleGridState.md`
- **Message:** GridState switch ReplaceGrid
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#toggleGridState -> [
    | next cur |
    cur := (model at: #gridState) asString.
    next := (cur == 'ReplaceGrid')
        ifTrue: [ model at: #gridState putImmutable: '' ]
        ifFalse: [ model at: #gridState putImmutable: 'ReplaceGrid' ].
    next at: #status putImmutable: ('GridState: ' , (next at: #gridState) asString)
].
```

## Host / emitter notes

- Toggle #gridState between empty and ReplaceGrid.
