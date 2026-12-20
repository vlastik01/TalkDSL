# Migration gap — Board.OverlayCell

- **Category:** `HandlerOrControl`
- **Source:** BugSweeper MainPage Grid cell — Board + ribbons + Play again
- **Message:** Same-cell siblings must not collapse; emit Overlay with BugBoard kept.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling of BugBoard.

## Implemented Smalltalk

```smalltalk
"Emitter composition (not an update branch):"
Overlay new
    add: (… BoardFrame Card → BugBoard …);
    add: (HorizontalStack new visible: (((model at: #gameRibbon) asString) = 'congrats'); …; yourself);
    add: (HorizontalStack new visible: (((model at: #gameRibbon) asString) = 'consolation'); …; yourself);
    add: (Button new text: 'Play another game?'; visible: ((model at: #showPlayAgain) == true); …; yourself);
    yourself
```

## Host / emitter notes

- `TalkDSLMvuEmitter.EmitBugBoardCellOverlay` when a Grid row shares one column and contains `Board`.
- Do not use `CollapseOverlayCells` alone for this pattern — it kept only Play again and dropped the Board.
- Live/desktop Overlay: layers with `alignment: #center` (ribbons / Play again) stay **content-sized and centered** — never stretch to a full-bleed red banner over the garden bed.
