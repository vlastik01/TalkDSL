# Migration gap — RunFilteredTestsExecute

- **Category:** `Other`
- **Source:** MAUI `TestAssemblyViewModel.RunFilteredTestsExecute`
- **Message:** Unsupported `IsBusy = true;`
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `RunFilteredTestsExecute_*` share subject.

## Implemented Smalltalk

`IsBusy` → `#isBusy` in model; clear after `#runFilteredTests` completes (`TestAssemblyPageApp`).

```smalltalk
"In init"
#isBusy -> false.
#runFilteredText -> ''.

"In update:model:"
#runFilteredTests -> [
    | next |
    next := (model at: #isBusy putImmutable: true)
        at: #status putImmutable: 'runFilteredTests fired'.
    next
        at: #isBusy putImmutable: false
        at: #runFilteredText putImmutable: 'Filtered run complete'
].
```

## Host / emitter notes

- Pair with ActivityIndicator pattern (`Label` opacity from `#isBusy`) when UI shows busy chrome.