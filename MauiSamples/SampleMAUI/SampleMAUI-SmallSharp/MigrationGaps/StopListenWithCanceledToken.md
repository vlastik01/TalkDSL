# Migration gap — StopListenWithCanceledToken

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/SpeechToTextViewModel.cs:216`
- **Message:** Local declaration uses unsupported C# expression: `using var canceledTokenSource = new CancellationTokenSource();`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `SpeechToTextPageApp` — Shared merge deferred (batch collision guard).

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

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/StopListenWithCanceledToken.md`).
