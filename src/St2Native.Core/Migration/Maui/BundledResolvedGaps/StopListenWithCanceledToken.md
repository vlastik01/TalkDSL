# Migration gap — StopListenWithCanceledToken

- **Category:** `Other`
- **Source:** `SpeechToTextViewModel` canceled token StopListenAsync
- **Message:** Local declaration uses unsupported C# expression: `using var canceledTokenSource = new CancellationTokenSource();`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Simulates canceled-token stop outcome in `#status` / `#state`.

```smalltalk
"In update:model:"
#stopListenWithCanceledToken -> [
    | next outcome |
    outcome := 'returned without an exception'.
    next := model at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next := next at: #state putImmutable: 'Stopped (canceled token)'.
    next at: #status putImmutable: ('StopListenAsync with a canceled token ' , outcome)
].
```

## Host / emitter notes

- Prefer declarative MVU in `SpeechToTextPageApp` over Platforms/*.st.
- Catalog symbol: `#stopListenWithCanceledToken` (also ` #todoGap` when subject matches).
