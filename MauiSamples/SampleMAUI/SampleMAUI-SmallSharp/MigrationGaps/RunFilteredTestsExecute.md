# Migration gap — RunFilteredTestsExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/TestAssemblyViewModel.cs:242`
- **Message:** Unsupported C# statement: `IsBusy = true;`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/RunFilteredTestsExecute.md`; apply in Shared `CommunityToolkitMauiSample.st` — `TestAssemblyPageApp` (`#runFilteredTests`, `#isBusy`)). Sibling `RunFilteredTestsExecute_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/RunFilteredTestsExecute.md` when remigrating other projects.
