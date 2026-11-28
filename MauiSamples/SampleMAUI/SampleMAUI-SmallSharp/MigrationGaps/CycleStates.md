# Migration gap — CycleStates

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Layouts/StateContainerViewModel.cs:42`
- **Message:** Unsupported C# statement: `CurrentState = StateKey.Loading;`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `StateContainerPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Cycles `#currentState` Loading → Success → Anything without `Task.Delay` or native StateContainer.

```smalltalk
"In update:model:"
#cycleStates -> [
    | next state |
    state := (model at: #currentState) asString.
    state := state match: #{
        '' -> [ 'Loading' ].
        'Loading' -> [ 'Success' ].
        'Success' -> [ 'Anything' ].
        'Anything' -> [ 'Loading' ].
        #_ -> [ 'Loading' ]
    }.
    next := model at: #currentState putImmutable: state.
    next at: #status putImmutable: ('State: ' , state)
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/CycleStates.md`).
