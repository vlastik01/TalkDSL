# Migration gap — IconTintColorBehavior

- **Category:** `Behavior`
- **Source:** MAUI `IconTintColorBehavior` on `Image`
- **Message:** Custom Behavior 'IconTintColorBehavior' on <Image> was hoisted to ViewModel stub #behavior_IconTintColorBehavior.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Declarative tint via `#toggleableIconTintColor` (pairs with `ChangeColor` catalog).

```smalltalk
"In update:model:"
#behavior_IconTintColorBehavior -> [
    | tint next |
    tint := (model at: #toggleableIconTintColor) asString.
    tint := (tint == '') ifTrue: [ '#FF0000' ] ifFalse: [ tint ].
    next := model at: #toggleableIconTintColor putImmutable: tint.
    next at: #status putImmutable: ('IconTint applied: ' , tint)
].
```

## Host / emitter notes

- Prefer declarative MVU in `IconTintColorBehaviorPageApp` over Platforms/*.st.
- Catalog symbol: `#behavior_IconTintColorBehavior` (also ` #todoGap` when subject matches).
