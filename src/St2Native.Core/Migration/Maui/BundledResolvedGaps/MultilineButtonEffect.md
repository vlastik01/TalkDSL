# Migration gap — MultilineButtonEffect

- **Category:** `Effect`
- **Source:** Xamarin `MultilineButtonEffect` on `Button`
- **Message:** Custom Effect `MultilineButtonEffect` hoisted to a ViewModel stub.
- **Status:** Resolved (bundled TalkDSL catalog + `MauiInteractionHoister`). Sibling `MultilineButtonEffect_*` gaps share subject.

## Implemented Smalltalk

`MultilineButtonEffect` only lets the caption wrap. Keep the Button `text:` (including newlines). No `#effect_MultilineButtonEffect` stub.

```smalltalk
add: (Button new
    text: 'Start Smart Shopping
by taking a photo';
    onTap: [ dispatch value: #photo ];
    yourself).
```

## Host / emitter notes

- Hoister records the effect as baked caption wrap; Live/desktop Button already honors newline text.
