# Migration gap — OnShowKeyboard

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/OnShowKeyboard.md`
- **Message:** ShowKeyboardAsync result
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#showKeyboard -> [
    | next |
    next := model at: #operationResult putImmutable: 'Show Succeeded'.
    next at: #status putImmutable: 'Show Succeeded'
].
```

## Host / emitter notes

- Store outcome in #operationResult.
