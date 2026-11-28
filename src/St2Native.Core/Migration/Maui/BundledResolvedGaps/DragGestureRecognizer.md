# Migration gap — DragGestureRecognizer

- **Category:** `Behavior`
- **Source:** MAUI `DragGestureRecognizer` on `AvatarView`
- **Message:** Gesture hoisted to stub `#gesture_DragGestureRecognizer`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DragGestureRecognizer_*` share subject.

## Implemented Smalltalk

Drag → `#gesture_DragGestureRecognizer` from tappable avatar chrome (`AvatarViewGesturesPageApp`).

```smalltalk
"In update:model:"
#gesture_DragGestureRecognizer -> [
    model at: #status putImmutable: 'Drag gesture recognized'
].

"In view:dispatch:"
add: (Card new
    width: 64; height: 64; cornerRadius: 32;
    add: (Label new text: 'AV'; alignment: #center; yourself);
    onTap: [ dispatch value: #gesture_DragGestureRecognizer ];
    yourself);
```

## Host / emitter notes

- MVP maps drag to `onTap:` / status; optional later: pan/drag host messages.
- Reuse `AvatarView` Card composition from bundled `AvatarView.md`.