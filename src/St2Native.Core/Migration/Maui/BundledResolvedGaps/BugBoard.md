# Migration gap — BugBoard

- **Category:** `HandlerOrControl`
- **Source:** BugSweeper sample `Board` AbsoluteLayout + `Tile` (tap flag / double-tap expose)
- **Message:** Custom MAUI Board → first-class TalkDSL `BugBoard` (Live Avalonia host + remigrate emitter).
- **Status:** Resolved (bundled TalkDSL catalog + Live host + desktop stub).

## Implemented Smalltalk

```smalltalk
#boardFlagged -> [
    model at: #flaggedTileCount putImmutable: (msg at: #value)
].
#boardStarted -> [
    | next |
    next := model at: #isGameInProgress putImmutable: true.
    next := next at: #gameRibbon putImmutable: ''.
    next := next at: #showPlayAgain putImmutable: false.
    next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })
].
#boardTick -> [
    | next sec |
    ((model at: #isGameInProgress) == true) ifFalse: [ ^ model ].
    sec := ((model at: #timeText) asString bugTimerNextSecond).
    next := model at: #timeText putImmutable: sec.
    next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })
].
#boardEnded -> [
    | next won |
    won := (msg at: #value) == true.
    next := model at: #isGameInProgress putImmutable: false.
    next := next at: #gameRibbon putImmutable: (won ifTrue: [ 'congrats' ] ifFalse: [ 'consolation' ]).
    next := next at: #showPlayAgain putImmutable: false.
    won ifTrue: [
        ^ next withCmd: (Cmd batch: #(
            (Cmd animate: #congratsRibbon)
            (Cmd delay: 1200 key: #bugEndPlay msg: #{ #type -> #sampleMsg. #msg -> #boardEndShowPlay })
        ))
    ].
    next withCmd: (Cmd batch: #(
        (Cmd animate: #consolationRibbon)
        (Cmd delay: 5000 key: #bugEndPlay msg: #{ #type -> #sampleMsg. #msg -> #boardEndShowPlay })
    ))
].
#boardEndShowPlay -> [
    | next |
    next := model at: #showPlayAgain putImmutable: true.
    next withCmd: (Cmd animate: #playAgainBtn)
].
#playAgainButtonClicked -> [
    | next gen |
    gen := ((model at: #boardGeneration) asString asInteger) + 1.
    next := model at: #boardGeneration putImmutable: gen.
    next := next at: #flaggedTileCount putImmutable: 0.
    next := next at: #timeText putImmutable: '0:00'.
    next := next at: #gameRibbon putImmutable: ''.
    next := next at: #showPlayAgain putImmutable: false.
    next at: #isGameInProgress putImmutable: false
].
```

## Host / emitter notes

- XAML `<local:Board>` → `TalkDSLMvuEmitter.EmitBugBoard` (`BugBoard new` + `boardKey:` / `boardGeneration:` / `onFlagged:` / `onStarted:` / `onEnded:`).
- Same-cell Grid (Board + ribbons + Play again) → `Overlay` via `EmitBugBoardCellOverlay` (do not collapse Board away).
- FormattedString FlaggedTileCount/BugCount → `ssBugCountLabel` → `flaggedTileCount` / `bugCount` label; timer `0:00` → `#timeText`.
- Play-again Button → `visible: ((model at: #showPlayAgain) == true)`; ribbons `congratulationsText` / `consolationText` → `#gameRibbon`.
- Live: `MainWindow` / `LiveDesktopAppWindow` `case "BugBoard"` retains tiles across MVU; `boardGeneration:` resets.
- Overlay: `alignment: #center` layers stay content-sized; Play again uses `padding: '20,0'` + `margin: '0,110,0,0'`; ribbons `margin: '0,0,0,110'` (MAUI offset). Button HeightRequest → MinHeight (never clip label).
- End-game: `#boardEnded` → `Cmd animate: #congratsRibbon` (scale+rotate) or `#consolationRibbon` (scale 5s) then `#boardEndShowPlay` → `Cmd animate: #playAgainBtn` (SpringOut scale).
- Desktop emitter: static grass checkerboard chrome stub.
- Interpreter: `String>>bugTimerNextSecond` for `m:ss` timer ticks.
- Assets: `MauiMigrator.CopyMauiImageAssets` copies `Resources/Images/**` into TalkDSL `Assets/` (flag / ladybug / stopwatch / bot).

## Contract

`MauiBehaviorRemigrateContracts` subject `BugBoard`.
