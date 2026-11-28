# Migration gap — Play

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/SpeechToTextViewModel.cs:115`
- **Message:** Local declaration uses unsupported C# expression: `var timeoutCancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(5));`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#play -> [
    | next spoken |
    spoken := (model at: #recognitionText) asString.
    spoken := (spoken == '') ifTrue: [ 'Welcome to .NET MAUI Community Toolkit!' ] ifFalse: [ spoken ].
    next := model at: #status putImmutable: ('Speak: ' , spoken).
    next at: #state putImmutable: 'Playing (MVP noop)'
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/SpeechToTextViewModel.cs:115
MAUI type: Play on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

