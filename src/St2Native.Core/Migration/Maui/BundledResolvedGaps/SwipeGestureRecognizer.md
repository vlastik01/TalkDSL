# Migration gap — SwipeGestureRecognizer

- **Category:** `Behavior`
- **Source:** MAUI `SwipeGestureRecognizer` on views
- **Message:** Hoisted stub `#gesture_SwipeGestureRecognizer`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `SwipeGestureRecognizer_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#gesture_SwipeGestureRecognizer -> [
    | dir |
    dir := (msg at: #direction) ifNil: [ 'Swipe' ] ifNotNil: [ (msg at: #direction) asString ].
    model at: #status putImmutable: (dir , ' gesture recognized')
].
```

## Host / emitter notes

- Prefer `onSwipe:` / direction buttons dispatching `#gesture_SwipeGestureRecognizer` with `#direction` over native recognizers until host exists.
- Optional: wire on Avatar `Card` stand-in from `AvatarView` catalog.