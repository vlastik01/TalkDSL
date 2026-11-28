# Migration gap — RunAllTestsExecute

- **Category:** `Other`
- **Source:** `TestAssemblyViewModel` `IsBusy = true`
- **Message:** Unsupported C# statement: `IsBusy = true;`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Sets `#isBusy` and status before simulated test run.

```smalltalk
"In update:model:"
#runAllTests -> [
    | next |
    next := model at: #isBusy putImmutable: true.
    next at: #status putImmutable: 'Running all tests…'
].
```

## Host / emitter notes

- Prefer declarative MVU in `TestAssemblyPageApp` over Platforms/*.st.
- Catalog symbol: `#runAllTests` (also ` #todoGap` when subject matches).
