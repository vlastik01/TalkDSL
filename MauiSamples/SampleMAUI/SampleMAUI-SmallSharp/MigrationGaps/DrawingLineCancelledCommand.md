# Migration gap — DrawingLineCancelledCommand

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1`
- **Message:** Unsupported log prepend statement.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineCancelled -> [
    | log next |
    log := 'DrawingLineCancelledCommand executed.', '
', '
', (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: 'Drawing line cancelled'
].
```

## Host / emitter notes

- Same `#logs` string pattern as `#addNewLine`, `#drawingLineStarted`, etc.
- DrawingView surface remains a separate control gap.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/DrawingLineCancelledCommand.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
