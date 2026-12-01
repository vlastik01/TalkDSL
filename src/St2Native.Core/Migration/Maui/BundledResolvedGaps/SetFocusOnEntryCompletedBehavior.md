# Migration gap — SetFocusOnEntryCompletedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `SetFocusOnEntryCompletedBehavior.NextElement` on `Entry`
- **Status:** Resolved — Live host + remigrate hoister/emitter.

## Remigrate (automatic)

`MauiInteractionHoister` maps attached `NextElement="{x:Reference Entry2}"` to:

```smalltalk
TextField new focusKey: #entry1; nextFocusKey: #entry2; yourself.
```

`SmallSharpMvuEmitter` emits those cascades on `TextField`. Live Enter/Return focuses `nextFocusKey:`.

## Implemented Smalltalk

```smalltalk
TextField new focusKey: #entry1; nextFocusKey: #entry2; yourself.
TextField new focusKey: #entry2; nextFocusKey: #entry3; yourself.
TextField new focusKey: #entry3; nextFocusKey: #entry4; yourself.
TextField new focusKey: #entry4; yourself.
```

## Host / emitter notes

- Live + desktop host: register `focusKey:`; on Enter/Return (tunnel `KeyDown`, not multiline) focus `nextFocusKey:` target.
- Prefer declarative props over Platforms/*.st.

