# Migration gap — CycleStates

- **Category:** `Other`
- **Source:** `StateContainerViewModel.CycleStates`
- **Message:** Unsupported C# statement: `CurrentState = StateKey.Loading;`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Cycles `#currentState` Loading → Success → Anything → default without `Task.Delay` or native StateContainer.

```smalltalk
"In update:model:"
#cycleStates -> [
    | next state |
    state := (model at: #currentState) asString.
    state := state match: #{
        '' -> [ 'Loading' ].
        'Loading' -> [ 'Success' ].
        'Success' -> [ 'Anything' ].
        'Anything' -> [ '' ].
        #_ -> [ 'Loading' ]
    }.
    next := model at: #currentState putImmutable: state.
    next at: #status putImmutable: ('State: ' , state)
].
```

## Host / emitter notes

- Prefer declarative MVU in `StateContainerPageApp` over Platforms/*.st.
- View switches card text from `#currentState`.
