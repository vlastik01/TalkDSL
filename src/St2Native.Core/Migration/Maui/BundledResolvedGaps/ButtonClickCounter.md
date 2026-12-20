# Migration gap — ButtonClickCounter

- **Category:** `Input`
- **Source:** `Button Clicked="OnButtonClicked"` + code-behind `clickTotal` / `"N button click(s)"` label
- **Message:** Migrated demos dispatched `#buttonClicked` with no update branch; the click label stayed `"0 button clicks"`.
- **Status:** Resolved (bundled TalkDSL catalog + emitter).

## Implemented Smalltalk

```smalltalk
#buttonClicked -> [
    | next count status |
    count := model at: #clickCount.
    (count == nil) ifTrue: [ count := 0 ].
    count := (count asInteger) + 1.
    status := (count asString) , ' button click' , (count = 1 ifTrue: [ '' ] ifFalse: [ 's' ]).
    next := model at: #clickCount putImmutable: count.
    next at: #clickStatus putImmutable: status
].
```

Label text: `(model at: #clickStatus) asString` (seed `'0 button clicks'` / `#clickCount -> 0` in `init`).

## Host / emitter notes

`MauiProjectScanner` sets `HasButtonClickCounter` when code-behind has `OnButtonClicked` / `clickTotal` and `"button click"`. `TalkDSLMvuEmitter` seeds `#clickCount` / `#clickStatus`, emits `#buttonClicked`, and rebinds the `"0 button clicks"` (or `x:Name="label"`) Label to `#clickStatus`.
