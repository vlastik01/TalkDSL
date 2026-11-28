# Migration gap — ParentClicked

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/ParentClicked.md`
- **Message:** DisplayAlertAsync Parent Clicked
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#parentClicked -> [
    model at: #status putImmutable: 'Parent Clicked'
].
```

## Host / emitter notes

- Parent onTap: → #parentClicked.
