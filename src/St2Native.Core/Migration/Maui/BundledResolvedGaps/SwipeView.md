# Migration gap — SwipeView

- **Category:** `Other`
- **Source:** MAUI `SwipeView` + `SwipeItem` (`RightItems`, `Command`)
- **Message:** Reveal context actions by swiping left; Delete removes the row.
- **Status:** Resolved (catalog `SwipeView` + Live `BuildSwipeView` + remigrate emitter).

## Implemented Smalltalk

```smalltalk
#deleteAnimal -> [
    | name items next |
    name := (msg at: #value) asString.
    items := (model at: #items) ifNil: [ #( ) ].
    next := items select: [ :a | (((a at: #name) asString) = name) not ].
    model at: #items putImmutable: next
].
```

View row:

```smalltalk
SwipeView new
  rightItems: (Button new text: 'Delete'; width: 88; backgroundColor: '#BE123C';
    onTap: [ dispatch value: #{ #type -> #deleteAnimal. #value -> name } ]; yourself);
  add: (Card … name / location / image …);
  yourself.
```

## Host / emitter notes

- **HOST_PARITY: SwipeViewReveal** — Live `BuildSwipeView` keeps Delete hidden until a left swipe (`IsVisible` only while open/dragging so DeepRose does not peek through Card cornerRadius). Do **not** show Delete inline on every row.
- Remigrate: `TalkDSLMvuEmitter` emits `SwipeView` / `swipeItemRow:dispatch:`; hoister maps `SwipeItem.Command` → `onTap:`.
