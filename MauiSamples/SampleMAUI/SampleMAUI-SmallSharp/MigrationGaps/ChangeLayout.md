# Migration gap — ChangeLayout

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/StateToBooleanConverterViewModel.cs:15`
- **Message:** Unsupported C# `switch` assigning `LayoutState` (`None` ↔ `Success`).
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`StateToBooleanConverterPageApp`) via declarative `#changeLayout` toggle. No `smallsharp.interop.json` / Platforms/*.st.

## Implemented Smalltalk

MAUI `ChangeLayoutCommand` toggles `LayoutState.None` ↔ `LayoutState.Success`. SmallSharp stores the name string in `#layoutState`.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#changeLayout -> [
    | next state isSuccess |
    state := (model at: #layoutState) asString.
    state := (state == 'Success') ifTrue: [ 'None' ] ifFalse: [ 'Success' ].
    isSuccess := state == 'Success'.
    next := model at: #layoutState putImmutable: state.
    next at: #status putImmutable: ('LayoutState is Success: ' , isSuccess asString)
].

"In view:dispatch:"
onTap: [ dispatch value: #changeLayout ];
add: (Label new text: ('The supplied value of LayoutState is Success: ' , (((model at: #layoutState) asString) == 'Success') asString); yourself);
```

## Host / emitter notes

- Prefer MVU string toggle over enum/interop.
- StateToBooleanConverter → compare `#layoutState` to `'Success'` in the view (or a derived status string).

## Platforms / interop

None. Do not add a `smallsharp.interop.json` mapping for this command.
