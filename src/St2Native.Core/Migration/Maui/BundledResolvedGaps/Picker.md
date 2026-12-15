# Migration gap — Picker

- **Category:** `Other`
- **Source:** MAUI `Picker` (e.g. CharactersValidationBehaviorPage)
- **Message:** No Picker widget in MVP; placeholder Label.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Picker_*` gaps share subject.

## Implemented Smalltalk

MAUI `Picker` → field opens a **real modal** over the live page:

- `Overlay` keeps the form as the bottom layer.
- `ModalLayer` paints a semi-transparent scrim (`#66000000`) so the page stays visible but grayed.
- Scrim absorbs outside taps (does **not** dismiss).
- Centered white sheet: `ListView` + grey **Done** (only Done closes / commits).

```smalltalk
"When #isPickerOpen"
^ Overlay new
    add: page;
    add: (ModalLayer new
        backgroundColor: '#66000000';
        add: (Card new
            width: 300;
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
        yourself);
    yourself.
```

## Host / emitter notes

- First-class `Picker` (`items:`, `selectedItem:`, `title:`, `onSelect:`): Live + desktop render Avalonia `ComboBox`; Android (`KotlinAndroidEmitter.cs`) renders `TalkDSLPicker` backed by native single-choice `AlertDialog`; iOS (`SwiftEmitter.cs`) renders `SsPickerView` backed by `SwiftUI.Menu`.
- Host parity check: `PickerControl` in `HostParityReport.Checks` (`HostParityReportTests`).
- Live + desktop hosts also implement `Overlay` (z-stack) and `ModalLayer` (scrim + centered child) when a modal sheet pattern is used.
- Outside click: blocked by scrim, no dismiss handler.
