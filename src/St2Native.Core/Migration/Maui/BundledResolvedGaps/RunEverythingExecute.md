# Migration gap — RunEverythingExecute

- **Category:** `Other`
- **Source:** Device test runner `HomeViewModel.RunEverything`
- **Message:** Unsupported `IsBusy = true` / test runner await.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling gaps share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#runEverything -> [
    | next |
    next := model at: #isBusy putImmutable: true.
    next at: #status putImmutable: 'Run Everything started (test runner stub)'
].
#todoGap -> [
    model at: #isBusy putImmutable: true
].
```

## Host / emitter notes

- Bind `#isBusy` to disable buttons / show ActivityIndicator in `view:dispatch:`.
- Optional later: real test runner via interop; keep MVU busy flag.