# Migration gap — ItemTapped

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/ItemTappedEventArgsConverterViewModel.cs:21`
- **Message:** Unsupported C# statement: `ArgumentNullException.ThrowIfNull(person);`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#itemTapped -> [
    | next name |
    name := (msg at: #value) asString.
    name := (name == nil) ifTrue: [ '' ] ifFalse: [ name ].
    next := (name == '')
        ifTrue: [ model at: #status putImmutable: 'Item Tapped (no item)' ]
        ifFalse: [
            | n |
            n := model at: #itemSelected putImmutable: name.
            n at: #status putImmutable: ('Item Tapped: ' , name , ' — Ok')
        ].
    next
].
```

## Host / emitter notes

- Pass row via #value on #itemTapped.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/ItemTappedEventArgsConverterViewModel.cs:21
MAUI type: ItemTapped on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

