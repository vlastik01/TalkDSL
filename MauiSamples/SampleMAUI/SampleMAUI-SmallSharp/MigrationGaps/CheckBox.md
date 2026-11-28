# Migration gap — CheckBox

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/BoolToObjectConverterPage.xaml:41`
- **Message:** MAUI control <CheckBox> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`BoolToObjectConverterPageApp`) via declarative `Switch` (`IsChecked` → `isOn:`) + BoolToObject color Card. Emitter maps `CheckBox` → `Switch`. Sibling `CheckBox_2` shares subject.

## Implemented Smalltalk

MAUI `CheckBox` / `IsChecked` + BoolToObjectConverter (true→Green, false→Red) → `Switch` + circular `Card` `backgroundColor:`.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#setIsChecked -> [
    | next checked color |
    checked := msg at: #value.
    color := (checked == true) ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ].
    next := model at: #isChecked putImmutable: checked.
    next := next at: #fillColor putImmutable: color.
    next at: #status putImmutable: ('Checked ' , checked asString)
].

"In view:dispatch:"
add: (Switch new
    isOn: (model at: #isChecked);
    onChange: [ :val | dispatch value: #{ #type -> #setIsChecked. #value -> val } ];
    yourself);
add: (Card new width: 100; height: 100; cornerRadius: 50; backgroundColor: (model at: #fillColor); yourself);
```

## Host / emitter notes

- Prefer `Switch` (`isOn:` / `onChange:`) over a custom CheckBox host or Platforms/*.st.
- Unbound CheckBox → `#isChecked` in the MVU model.

## Platforms / interop

None.
