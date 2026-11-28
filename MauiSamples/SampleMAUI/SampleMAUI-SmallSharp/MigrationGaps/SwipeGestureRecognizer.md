# Migration gap — SwipeGestureRecognizer

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewGesturesPage.xaml:85`
- **Message:** Gesture 'SwipeGestureRecognizer' on <AvatarView> was hoisted to stub #gesture_SwipeGestureRecognizer.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Map swipe/pan gestures to explicit MVU messages if needed.

## Suggested Smalltalk

```smalltalk
"Stub for MAUI Behavior SwipeGestureRecognizer on <AvatarView>."
"In view:dispatch: wire the control event, e.g.:"
"  onTap: [ dispatch value: #gesture_SwipeGestureRecognizer ];"
#gesture_SwipeGestureRecognizer -> [
    model at: #status putImmutable: 'TODO: implement SwipeGestureRecognizer'.
].
```

## Host / emitter notes

Wire a widget event on <AvatarView> (onTap:/onChange:/onSubmit:) that dispatches #gesture_SwipeGestureRecognizer. Ensure LiveDesktop and emitters invoke the block.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#gesture_SwipeGestureRecognizer -> [
    | dir |
    dir := (msg at: #direction) ifNil: [ 'Swipe' ] ifNotNil: [ (msg at: #direction) asString ].
    model at: #status putImmutable: (dir , ' gesture recognized')
].
```

