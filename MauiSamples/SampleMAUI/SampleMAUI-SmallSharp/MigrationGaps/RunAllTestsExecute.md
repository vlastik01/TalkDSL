# Migration gap — RunAllTestsExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/TestAssemblyViewModel.cs:229`
- **Message:** Unsupported C# statement: `IsBusy = true;`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `TestAssemblyPageApp` — Shared merge deferred (batch collision guard).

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

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/RunAllTestsExecute.md`).
