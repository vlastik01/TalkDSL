# Migration gap — CycleStates

- **Category:** `Other`
- **Source:** `StateContainerViewModel.CycleStates`
- **Message:** Unsupported C# statement: `CurrentState = StateKey.Loading;`
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

MAUI `CycleStates` uses `Task.Delay(2000)` between Loading → Success → Anything → default.
TalkDSL mirrors that with `Cmd delay:` (and `#sampleMsg` wrapping so AppShell forwards ticks).

```smalltalk
StateContainerPageApp >> sampleDelay: ms key: key msg: inner [
    ^ Cmd delay: ms key: key msg: #{ #type -> #sampleMsg. #msg -> inner }
]

"In update:model:"
#sampleMsg -> [ self update: (msg at: #msg) model: model ].
#cycleStates -> [
    | next |
    ((model at: #canCycleStateChange) == false) ifTrue: [ ^ model ].
    next := model at: #currentState putImmutable: 'Loading'.
    next := next at: #canCycleStateChange putImmutable: false.
    next := next at: #status putImmutable: 'State: Loading'.
    next withCmd: (self sampleDelay: 2000 key: #cycleStates msg: #cycleStatesAdvance)
].
#cycleStatesAdvance -> [
    | next state |
    state := (model at: #currentState) asString.
    state := state match: #{
        'Loading' -> [ 'Success' ].
        'Success' -> [ 'Anything' ].
        'Anything' -> [ '' ].
        #_ -> [ '' ]
    }.
    next := model at: #currentState putImmutable: state.
    next := next at: #status putImmutable: ('State: ' , ((state = '') ifTrue: [ '(default)' ] ifFalse: [ state ])).
    (state = '')
        ifTrue: [
            next := next at: #canCycleStateChange putImmutable: true.
            next withCmd: (Cmd cancel: #cycleStates)
        ]
        ifFalse: [
            next withCmd: (self sampleDelay: 2000 key: #cycleStates msg: #cycleStatesAdvance)
        ]
].
```

## Host / emitter notes

- Prefer declarative MVU in `StateContainerPageApp` over Platforms/*.st.
- View switches card text from `#currentState`.
- Do not leave a one-step-per-tap stub — MAUI auto-cycles on one button press.
