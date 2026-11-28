# Migration gap — IconTintColorBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/IconTintColorBehaviorPage.xaml:61`
- **Message:** Custom Behavior 'IconTintColorBehavior' on <Image> was hoisted to ViewModel stub #behavior_IconTintColorBehavior.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `IconTintColorBehaviorPageApp` — Shared merge deferred (batch collision guard).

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

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Resolved in batch-4 catalog (`BundledResolvedGaps/IconTintColorBehavior.md`).
