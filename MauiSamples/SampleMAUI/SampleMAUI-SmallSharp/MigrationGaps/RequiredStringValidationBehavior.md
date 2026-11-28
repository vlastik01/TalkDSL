# Migration gap — RequiredStringValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/RequiredStringValidationBehaviorPage.xaml:33`
- **Message:** Custom Behavior 'RequiredStringValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_RequiredStringValidationBehavior.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Port platform drawing/handlers into Platforms/*.st or smallsharp.interop.json.

## Implemented Smalltalk

Exact match `123` and required substring `123`.

```smalltalk
"In init:"
^ #{
    #exactText -> ''.
    #substringText -> ''.
    #exactValid -> false.
    #substringValid -> false.
    #status -> ''
}.

"In update:model:"
#behavior_RequiredStringValidationBehavior -> [
    | next text |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    next := model at: #exactText putImmutable: text.
    next := next at: #exactValid putImmutable: (text == '123').
    next at: #status putImmutable: ((text == '123') ifTrue: [ 'Exact match' ] ifFalse: [ 'Exact mismatch' ])
].
#setSubstringText -> [
    | next text ok |
    text := (msg at: #value) asString.
    ok := text includesSubstring: '123'.
    next := model at: #substringText putImmutable: text.
    next := next at: #substringValid putImmutable: ok.
    next at: #status putImmutable: (ok ifTrue: [ 'Substring OK' ] ifFalse: [ 'Substring missing 123' ])
].
```


## Host / emitter notes

Wire a widget event on <Entry> (onTap:/onChange:/onSubmit:) that dispatches #behavior_RequiredStringValidationBehavior. Ensure LiveDesktop and emitters invoke the block.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Source: /Users/vlastik01/FabulousProjects/SampleMAUI/Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/RequiredStringValidationBehaviorPage.xaml:33
MAUI type: RequiredStringValidationBehavior on <Entry>
Suggested message: #behavior_RequiredStringValidationBehavior
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

