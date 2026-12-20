# Migration gap — FormattedString

- **Category:** `Other`
- **Source:** MAUI `Label.FormattedText` / `Span` trees (BugSweeper hints, stats)
- **Message:** Span concatenation must keep interstitial spaces; board bindings stamp `ssBugCountLabel`.
- **Status:** Resolved (bundled TalkDSL catalog + MauiXamlParser).

## Implemented Smalltalk

```smalltalk
"Hint labels (Span 'Tap' + Span ' to flag…'):"
Label new text: 'Tap to flag or unflag a potential bug.'; yourself

"Board FlaggedTileCount / BugCount FormattedString:"
Label new text: (((model at: #flaggedTileCount) asString) , ' / ' , ((model at: #bugCount) asString) , ' bugs'); yourself
```

## Host / emitter notes

- `MauiXamlParser.ApplyFormattedText` does **not** Trim leading/trailing spaces on each Span (avoids `Tapto`).
- Binding Spans with `FlaggedTileCount` / `BugCount` set `ssBugCountLabel` for `TalkDSLMvuEmitter`.
