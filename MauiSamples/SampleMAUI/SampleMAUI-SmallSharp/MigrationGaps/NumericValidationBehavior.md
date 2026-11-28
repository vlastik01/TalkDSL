# Migration gap — NumericValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/NumericValidationBehaviorPage.xaml:34`
- **Message:** Custom Behavior 'NumericValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_NumericValidationBehavior.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `NumericValidationBehaviorPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Parses numeric text; sets `#isValid` (min 1, max 100).

```smalltalk
"In update:model:"
#behavior_NumericValidationBehavior -> [
    | text val valid next |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    val := (text asNumber) ifNil: [ nil ].
    valid := (val == nil) ifFalse: [
        (val >= 1) ifTrue: [ val <= 100 ] ifFalse: [ false ]
    ] ifTrue: [ false ].
    next := model at: #inputText putImmutable: text.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid number' ] ifFalse: [ 'Invalid number' ])
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Resolved in batch-4 catalog (`BundledResolvedGaps/NumericValidationBehavior.md`).
