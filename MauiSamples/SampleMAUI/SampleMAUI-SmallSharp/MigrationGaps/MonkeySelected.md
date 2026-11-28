# Migration gap — MonkeySelected

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/TouchBehavior/TouchBehaviorViewModel.cs:31`
- **Message:** Complex conditional statement: `if (string.IsNullOrEmpty(monkey)) 		{ 			await DisplayAlertAsync("No monkey selected", token); 		...`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#monkeySelected -> [
    | monkey |
    monkey := (msg at: #value) asString.
    monkey := (monkey == nil) ifTrue: [ '' ] ifFalse: [ monkey ].
    (monkey == '')
        ifTrue: [ model at: #status putImmutable: 'No monkey selected' ]
        ifFalse: [ model at: #status putImmutable: ('Selected monkey: ' , monkey) ]
].
```

## Host / emitter notes

- Branch on empty #value string.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/TouchBehavior/TouchBehaviorViewModel.cs:31
MAUI type: MonkeySelected on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

