# Migration gap — ImageTouchBehavior

- **Category:** `Behavior`
- **Source:** MAUI `ImageTouchBehavior` on `Image`
- **Message:** Hoisted stub `#behavior_ImageTouchBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ImageTouchBehavior_*` share subject.

## Implemented Smalltalk

`Image` uses `source:` / `pressedSource:` / `onTap:` (hoisted from DefaultImageSource / PressedImageSource / Command).

```smalltalk
"In update:model:"
#increaseTouchCount -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].
#increaseImageTouchCount -> [
    | next |
    next := model at: #imageTouchCount putImmutable: ((model at: #imageTouchCount) + 1).
    next at: #touchCount putImmutable: ((next at: #touchCount) + 1)
].
#behavior_ImageTouchBehavior -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].

"In view:dispatch:"
add: (Image new
    source: 'button.png';
    pressedSource: 'button_pressed.png';
    width: 100; height: 100;
    onTap: [ dispatch value: #increaseTouchCount ];
    yourself);
```

## Host / emitter notes

- `MauiInteractionHoister.TryHoistImageTouchBehavior` copies Default/Pressed image sources onto the Image node.
- Live host swaps `pressedSource:` while pressed; dispatch `onTap:` on release.
- Remigrate contract: Shared must contain `pressedSource:` and `onTap:`.
