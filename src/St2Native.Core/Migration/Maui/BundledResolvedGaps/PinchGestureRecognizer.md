# Migration gap — PinchGestureRecognizer

- **Category:** `Behavior`
- **Source:** See SampleMAUI `MigrationGaps/PinchGestureRecognizer.md`
- **Message:** Hoisted #gesture_PinchGestureRecognizer
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#gesture_PinchGestureRecognizer -> [
    model at: #status putImmutable: 'Pinch gesture recognized'
].
```

## Host / emitter notes

- Dispatch pinch stub from gesture/onTap until pinch host exists.
