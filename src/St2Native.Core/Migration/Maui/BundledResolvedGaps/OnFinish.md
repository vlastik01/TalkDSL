# Migration gap — OnFinish

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/OnFinish.md`
- **Message:** UpdatingPopupViewModel OnFinish page guard
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#onFinish -> [
    | next |
    next := model at: #isPopupOpen putImmutable: false.
    next at: #status putImmutable: 'Updating popup finished'
].
```

## Host / emitter notes

- Close via #isPopupOpen false + #status.
