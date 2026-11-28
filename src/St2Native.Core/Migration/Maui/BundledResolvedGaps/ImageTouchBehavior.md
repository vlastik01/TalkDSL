# Migration gap — ImageTouchBehavior

- **Category:** `Behavior`
- **Source:** MAUI `ImageTouchBehavior` on `Image`
- **Message:** Hoisted stub `#behavior_ImageTouchBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ImageTouchBehavior_*` share subject.

## Implemented Smalltalk

`Image` `onTap:` dispatches behavior message; increment `#imageTouchCount` in `TouchBehaviorPageApp`.

```smalltalk
"In update:model:"
#increaseImageTouchCount -> [
    | next |
    next := model at: #imageTouchCount putImmutable: ((model at: #imageTouchCount) + 1).
    next at: #status putImmutable: 'image touched'
].
#behavior_ImageTouchBehavior -> [
    model at: #status putImmutable: 'behavior_ImageTouchBehavior fired'
].

"In view:dispatch:"
add: (Image new source: 'button.png'; width: 100; height: 100;
    onTap: [ dispatch value: #increaseImageTouchCount ];
    yourself);
```

## Host / emitter notes

- Wire `Image` `onTap:` in view; keep counts in `update:model:`.