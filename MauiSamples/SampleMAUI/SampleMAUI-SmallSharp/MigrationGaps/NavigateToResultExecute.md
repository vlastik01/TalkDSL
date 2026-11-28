# Migration gap — NavigateToResultExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/TestAssemblyViewModel.cs:253`
- **Message:** Complex conditional statement: `if (testCase == null) 				return;`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/NavigateToResultExecute.md`; apply in Shared `CommunityToolkitMauiSample.st` — `TestAssemblyPageApp` (`#navigateToResult`)). Sibling `NavigateToResultExecute_*` gaps share subject.

## Implemented Smalltalk

Null-guard in `update:model:` before navigation side effect (`TestAssemblyPageApp`).

```smalltalk
"In update:model:"
#navigateToResult -> [
    | case |
    case := msg at: #value.
    (case == nil)
        ifTrue: [ model at: #status putImmutable: 'No test case selected' ]
        ifFalse: [
            (model at: #status putImmutable: ('Navigating to result: ' , case asString))
                at: #selectedTestCase putImmutable: case
        ]
].

"In view:dispatch: — ListView row"
onSelect: [ :item |
    dispatch value: #{ #type -> #navigateToResult. #value -> item }
];
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/NavigateToResultExecute.md` when remigrating other projects.
