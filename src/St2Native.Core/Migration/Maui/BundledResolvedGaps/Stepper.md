# Migration gap — Stepper

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/Stepper.md`
- **Message:** MAUI Stepper placeholder
- **Status:** Resolved (bundled SmallSharp catalog). Sibling Stepper_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#incrementStepper -> [
    | next v |
    v := (model at: #value) + 1.
    next := model at: #value putImmutable: v.
    next at: #status putImmutable: ('Stepper value: ' , v asString)
].
#decrementStepper -> [
    | next v |
    v := (model at: #value) - 1.
    next := model at: #value putImmutable: v.
    next at: #status putImmutable: ('Stepper value: ' , v asString)
].
```

## Host / emitter notes

- Use decrement/increment messages on #value.
