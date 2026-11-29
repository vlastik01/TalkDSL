# Migration gap — Picker

- **Category:** `Other`
- **Source:** MAUI `Picker` (e.g. CharactersValidationBehaviorPage)
- **Message:** No Picker widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Picker_*` gaps share subject.

## Implemented Smalltalk

MAUI `Picker` → field that opens a modal sheet (`#isPickerOpen`): dimmed `Card`, white sheet, `ListView` of items with `#pickerDraft` / `selectedItem:`, grey **Done** button.

```smalltalk
"In init:"
#characterTypes -> #( 'LowercaseLetter' 'UppercaseLetter' 'Letter' 'Digit' 'Alphanumeric' 'Any' ).
#characterType -> 'Digit'.
#pickerDraft -> 'Digit'.
#isPickerOpen -> false.

"In update:model:"
#openCharacterTypePicker -> [
    (model at: #pickerDraft putImmutable: (model at: #characterType))
        at: #isPickerOpen putImmutable: true
].
#selectPickerDraft -> [
    model at: #pickerDraft putImmutable: (msg at: #value) asString
].
#confirmCharacterType -> [
    ((model at: #characterType putImmutable: (model at: #pickerDraft))
        at: #isPickerOpen putImmutable: false)
].

"In view:dispatch: — field"
Card new
    padding: 12;
    backgroundColor: '#FFFFFF';
    onTap: [ dispatch value: #openCharacterTypePicker ];
    add: (Label new text: (model at: #characterType) asString; yourself);
    yourself.

"When #isPickerOpen — sheet"
Card new
    backgroundColor: '#80000000';
    padding: 36;
    add: (Card new
        backgroundColor: '#FFFFFF';
        cornerRadius: 14;
        add: (VerticalStack new
            add: (ScrollView new
                height: 280;
                add: (ListView new
                    items: (model at: #characterTypes);
                    selectedItem: (model at: #pickerDraft);
                    onSelect: [ :item | dispatch value: #{ #type -> #selectPickerDraft. #value -> item asString } ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Done';
                backgroundColor: '#E5E5EA';
                foregroundColor: '#1C1C1E';
                onTap: [ dispatch value: #confirmCharacterType ];
                yourself);
            yourself);
        yourself);
    yourself.
```

## Host / emitter notes

- Prefer modal sheet + `ListView` over Platforms/*.st dropdown.
- Dim backdrop uses `#80000000` (Avalonia `#AARRGGBB`).
