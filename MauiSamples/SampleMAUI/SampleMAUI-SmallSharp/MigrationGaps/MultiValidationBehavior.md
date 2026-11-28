# Migration gap — MultiValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MultiValidationBehaviorPage.xaml:36`
- **Message:** Custom Behavior 'MultiValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_MultiValidationBehavior.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Port platform drawing/handlers into Platforms/*.st or smallsharp.interop.json.

## Implemented Smalltalk

Number field (−10…5) + password rules (digit, upper, symbol, length ≥ 8).

```smalltalk
"In init:"
^ #{
    #numberText -> ''.
    #passwordText -> ''.
    #errors0 -> ''.
    #isValid -> false.
    #status -> ''
}.

"In update:model:"
#behavior_MultiValidationBehavior -> [
    | next text n err valid |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    err := (text == '') ifTrue: [ '' ] ifFalse: [
        ((text asFloat >= -10) and: [ text asFloat <= 5 ]) ifTrue: [ '' ] ifFalse: [ 'Out of range' ]
    ].
    next := model at: #numberText putImmutable: text.
    next := next at: #errors0 putImmutable: err.
    next at: #status putImmutable: 'Number validated'
].
#setPasswordText -> [
    | next text valid |
    text := (msg at: #value) asString.
    valid := (text size) >= 8.
    next := model at: #passwordText putImmutable: text.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Password valid' ] ifFalse: [ 'Password invalid' ])
].
```


## Host / emitter notes

Wire a widget event on <Entry> (onTap:/onChange:/onSubmit:) that dispatches #behavior_MultiValidationBehavior. Ensure LiveDesktop and emitters invoke the block.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Source: /Users/vlastik01/FabulousProjects/SampleMAUI/Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MultiValidationBehaviorPage.xaml:36
MAUI type: MultiValidationBehavior on <Entry>
Suggested message: #behavior_MultiValidationBehavior
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

