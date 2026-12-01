# Migration gap — TouchBehavior

- **Category:** `Behavior`
- **Source:** CommunityToolkit `TouchBehavior` on layouts / ContentView / Border
- **Message:** Hoisted stub `#behavior_TouchBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `TouchBehavior_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#increaseTouchCount -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].
#increaseLongPressCount -> [
    model at: #longPressCount putImmutable: ((model at: #longPressCount) + 1)
].
#behavior_TouchBehavior -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].

"In view:dispatch: — MauiInteractionHoister bakes Command → onTap:, LongPressCommand → onLongPress:,
PressedScale/Opacity → animateOnTap:, HoveredScale/HoveredBackgroundColor → hoveredScale:/hoveredBackgroundColor:."
add: (HorizontalStack new
    padding: 20;
    backgroundColor: '#000000';
    hoveredBackgroundColor: '#6E6E73';
    hoveredScale: 1.2;
    alignment: #center;
    onTap: [ dispatch value: #increaseTouchCount ];
    onLongPress: [ dispatch value: #increaseLongPressCount ];
    add: (Label new text: 'TITLE'; fontSize: 24; color: #white; yourself);
    yourself);
```

## Host / emitter notes

- `MauiInteractionHoister.TryHoistTouchBehavior` → `onTap:` / `onLongPress:` / `animateOnTap:` / hover + pressed color/rotation props.
- Live Avalonia: hover scale+fill; press holds PressedScale/Opacity or PressedBackgroundColor+PressedRotation until release.
- Remigrate contract: Shared must contain `onTap:`, `onLongPress:`, `hoveredScale:`, `hoveredBackgroundColor:` when present in XAML.
