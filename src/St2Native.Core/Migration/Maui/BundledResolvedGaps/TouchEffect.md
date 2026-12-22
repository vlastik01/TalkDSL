# Migration gap — TouchEffect

- **Category:** `Effect`
- **Source:** TouchTracking `TouchEffect` (`TapAction` / `TouchAction`)
- **Message:** Custom Effect `TouchEffect` hoisted to a ViewModel stub.
- **Status:** Resolved (bundled TalkDSL catalog + `MauiInteractionHoister`). Sibling `TouchEffect_*` gaps share subject.

## Implemented Smalltalk

Map `TapAction` to `onTap:` on the host view. Continuous touch tracking stays on the platform host; the tap still dispatches an MVU message.

```smalltalk
add: (Image new
    source: 'capture';
    onTap: [ dispatch value: #takePhoto ];
    yourself).
```

## Host / emitter notes

- Hoister copies `TapAction` onto `HoistedEventCommands["onTap"]`.
