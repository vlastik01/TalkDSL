# Migration gap — NavigateToResultExecute

- **Category:** `Other`
- **Source:** MAUI `TestAssemblyViewModel.NavigateToResultExecute`
- **Message:** Complex conditional `if (testCase == null) return;`
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `NavigateToResultExecute_*` share subject.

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

- Keep early-return logic deterministic in `update:model:`; no interop for test runner navigation in samples.