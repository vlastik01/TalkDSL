# Migration gap — RadioButton

- **Category:** `Other`
- **Source:** MAUI `RadioButton` (e.g. PopupLayoutAlignmentPage, StatusBarBehaviorPage)
- **Message:** First-class TalkDSL `RadioButton` (Avalonia RadioButton).
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `RadioButton_*` share subject.

## Implemented Smalltalk

```smalltalk
"In view:dispatch: — exclusive HorizontalOptions group"
add: (HorizontalStack new
    spacing: 24;
    add: (RadioButton new
        text: 'Start';
        isChecked: (((model at: #horizontal) asString) = 'Start');
        group: 'HorizontalLayoutOptions';
        onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{ #type -> #setHorizontal. #value -> 'Start' } ] ];
        yourself);
    add: (RadioButton new
        text: 'Center';
        isChecked: (((model at: #horizontal) asString) = 'Center');
        group: 'HorizontalLayoutOptions';
        onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{ #type -> #setHorizontal. #value -> 'Center' } ] ];
        yourself);
    add: (RadioButton new
        text: 'End';
        isChecked: (((model at: #horizontal) asString) = 'End');
        group: 'HorizontalLayoutOptions';
        onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{ #type -> #setHorizontal. #value -> 'End' } ] ];
        yourself);
    yourself).
```

## Host / emitter notes

- Props: `isChecked:` `text:` `group:` (MAUI `GroupName`) `onChange:`.
- Live + desktop hosts map to Avalonia `RadioButton`; `onChange` fires only when checked becomes true.
- Fresh migrate emits `RadioButton new` from MAUI `<RadioButton>`.
