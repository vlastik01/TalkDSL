# Migration gap — PointDrawnCommand

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1`
- **Message:** Unsupported C# statement appending point coordinates to `Logs`.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `DrawingViewPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Appends simulated point coords to `#logs` from message payload.

```smalltalk
"In update:model:"
#pointDrawn -> [
    | x y line next |
    x := ((msg at: #x) == nil) ifTrue: [ 0 ] ifFalse: [ msg at: #x ].
    y := ((msg at: #y) == nil) ifTrue: [ 0 ] ifFalse: [ msg at: #y ].
    line := 'PointDrawnCommand executed.', String crlf, 'Point: ', x asString, ':', y asString.
    next := model at: #logs putImmutable: (line, String crlf, (model at: #logs) asString).
    next at: #status putImmutable: 'Point drawn'
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/PointDrawnCommand.md`).
