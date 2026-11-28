# Migration gap — DragGestureRecognizer

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewGesturesPage.xaml:54`
- **Message:** Gesture 'DragGestureRecognizer' on <AvatarView> was hoisted to stub #gesture_DragGestureRecognizer.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/DragGestureRecognizer.md`; apply in Shared `CommunityToolkitMauiSample.st` — `AvatarViewGesturesPageApp` (`#gesture_DragGestureRecognizer`)). Sibling `DragGestureRecognizer_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/DragGestureRecognizer.md` when remigrating other projects.
