# Migration gap — BorderlessEntryEffect

- **Category:** `Effect`
- **Source:** Xamarin `BorderlessEntryEffect` on `Entry`
- **Message:** Custom Effect `BorderlessEntryEffect` hoisted to a ViewModel stub.
- **Status:** Resolved (bundled TalkDSL catalog + `MauiInteractionHoister`). Sibling `BorderlessEntryEffect_*` gaps share subject.

## Implemented Smalltalk

`BorderlessEntryEffect` only removes the platform underline. Bake `borderThickness: 0` on the `TextField`; no `#effect_BorderlessEntryEffect` stub.

```smalltalk
add: (TextField new
    text: (model at: #email) asString;
    borderThickness: 0;
    onChange: [ :val | dispatch value: #{ #type -> #setEmail. #value -> val } ];
    yourself).
```

## Host / emitter notes

- Hoister sets `BorderThickness=0` and `BorderColor=Transparent` on the Entry.
- Emitter writes `borderThickness: 0`.
