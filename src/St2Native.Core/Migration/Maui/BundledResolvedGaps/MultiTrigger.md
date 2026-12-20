# Migration gap — MultiTrigger

- **Category:** `Behavior`
- **Source:** MAUI `MultiTrigger` BindingConditions on Entry `Text.Length`
- **Message:** MultiTrigger on Button.IsEnabled.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `MultiTrigger_*` share subject.

## Implemented Smalltalk

```smalltalk
"Save stays enabled when either email or phone has text."
#setEmail -> [
    model at: #email putImmutable: (msg at: #value)
].
```

## Host / emitter notes

- `MauiTriggerParityHoister` stamps `ssEnabledWhen` from BindingConditions.
- Save: enabled when any watched Entry length is greater than 0.
- Login with converter `dataHasBeenEntered`: enabled when every watched Entry length is greater than 0.
