# Migration gap — Stepper

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MaxLengthReachedBehaviorPage.xaml:28`
- **Message:** MAUI control <Stepper> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.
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

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MaxLengthReachedBehaviorPage.xaml:28
MAUI type: Stepper on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

