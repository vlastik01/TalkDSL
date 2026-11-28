# Migration gap — ImageTouchBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/TouchBehavior/TouchBehaviorPage.xaml:40`
- **Message:** Custom Behavior 'ImageTouchBehavior' on <Image> was hoisted to ViewModel stub #behavior_ImageTouchBehavior.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/ImageTouchBehavior.md`; apply in Shared `CommunityToolkitMauiSample.st` — `TouchBehaviorPageApp` (`#increaseImageTouchCount`)). Sibling `ImageTouchBehavior_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/ImageTouchBehavior.md` when remigrating other projects.
