# Migration gap — CheckBox

- **Category:** `Other`
- **Source:** MAUI `CheckBox` (`IsChecked`) + boolean `DataTrigger`
- **Message:** First-class `CheckBox` widget (`isChecked:` / `onChange:`) across Live, Desktop, SwiftUI, and Kotlin Compose.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` first-class `CheckBox` + boolean `DataTrigger` emission). Sibling `CheckBox_*` share subject.

## Implemented Smalltalk

MAUI `CheckBox` → `CheckBox` with `isChecked:` / `onChange:` and `#isChecked` (or bound path), and boolean `DataTrigger` (`Value="True"`/`"False"`) emits live `ifTrue:ifFalse:` directly against `#isChecked`.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#setIsChecked -> [
    model at: #isChecked putImmutable: ((msg at: #value) == true)
].

"In view:dispatch:"
add: (CheckBox new
    isChecked: (model at: #isChecked);
    alignment: #center;
    onChange: [ :val | dispatch value: #{ #type -> #setIsChecked. #value -> val } ];
    yourself);
add: (Label new
    text: (((model at: #isChecked) == true) ifTrue: [ 'CheckBox is now True' ] ifFalse: [ 'CheckBox is now False' ]);
    alignment: #center;
    yourself);
```

## Host / emitter notes

- `BuiltInClassCatalog`, Live (`MainWindow.axaml.cs`), Desktop (`CSharpDesktopEmitter.cs`), iOS (`SwiftEmitter.cs`), and Android (`KotlinAndroidEmitter.cs`) all render first-class `CheckBox` and honor per-child `alignment: #center` inside `VerticalStack`.
