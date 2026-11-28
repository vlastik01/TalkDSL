# Migration gap — PanGestureRecognizer

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewGesturesPage.xaml:74`
- **Message:** Hoisted stub `#gesture_PanGestureRecognizer`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#gesture_PanGestureRecognizer -> [
    model at: #status putImmutable: 'Pan gesture recognized'
].

"In view:dispatch:"
"Wire pan proxy on Avatar chrome (Card) — drag not in MVP; onTap dispatches stub:"
add: (Card new
    onTap: [ dispatch value: #gesture_PanGestureRecognizer ];
    yourself).
```

## Host / emitter notes

- Full pan vectors need a platform gesture host later; MVU message preserves migration routing.
- Pair with `#gesture_SwipeGestureRecognizer`, `#gesture_PinchGestureRecognizer` on same page.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/PanGestureRecognizer.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
