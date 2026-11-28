# Migration gap — ToggleNotFoundState

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Layouts/StateContainerViewModel.cs:67`
- **Message:** Unsupported switch assigning `NotFoundState`.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `StateContainerPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Toggles `#notFoundState` between empty and `NotFound` like MAUI switch expression.

```smalltalk
"In update:model:"
#toggleNotFoundState -> [
    | next cur |
    cur := (model at: #notFoundState) asString.
    cur := (cur == 'NotFound') ifTrue: [ '' ] ifFalse: [ 'NotFound' ].
    next := model at: #notFoundState putImmutable: cur.
    next at: #status putImmutable: ('NotFoundState: ' , ((cur == '') ifTrue: [ 'null' ] ifFalse: [ cur ]))
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/ToggleNotFoundState.md`).
