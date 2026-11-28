# Migration gap — NullableBoolComponentWithLabel

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/IsStringNotNullOrEmptyConverterPage.xaml:32`
- **Message:** MAUI control <NullableBoolComponentWithLabel> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

MAUI shows bool + caption from `IsStringNotNullOrEmpty`. SmallSharp composes `Label` + `Switch` bound to `#hasText`.

```smalltalk
"In init:"
^ #{
    #labelText -> ''.
    #hasText -> false.
    #status -> ''
}.

"In update:model:"
#setLabelText -> [
    | next empty |
    next := model at: #labelText putImmutable: (msg at: #value).
    empty := ((msg at: #value) asString) == ''.
    next := next at: #hasText putImmutable: (empty ifTrue: [ false ] ifFalse: [ true ]).
    next at: #status putImmutable: ('hasText: ' , ((next at: #hasText) asString))
].

"In view:dispatch:"
add: (HorizontalStack new
    spacing: 8;
    add: (Label new text: 'Value is not null or empty:'; color: '#888888'; yourself);
    add: (Switch new isOn: (model at: #hasText); yourself);
    yourself).
```


## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/IsStringNotNullOrEmptyConverterPage.xaml:32
MAUI type: NullableBoolComponentWithLabel on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

