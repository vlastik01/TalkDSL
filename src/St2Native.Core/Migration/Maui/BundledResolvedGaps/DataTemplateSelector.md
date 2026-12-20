# Migration gap — DataTemplateSelector

- **Category:** `Other`
- **Source:** MAUI `DataTemplateSelector` assigned as `CollectionView.ItemTemplate`
- **Status:** Resolved
- **Message:** Selector templates expand and the row chooses valid or invalid.

## Implemented Smalltalk

`ItemTemplate="{StaticResource personDataTemplateSelector}"` expands `ValidTemplate` and `InvalidTemplate`. The selector's `DateOfBirth.Year >= 1980` rule becomes a live branch. Code-behind `new Person { DateOfBirth = new DateTime(...) }` seeds `#dateOfBirth`, `#dateOfBirthYear`, `#name`, and `#location`.

```smalltalk
itemRow: item dispatch: dispatch [
    ^ (((item at: #dateOfBirthYear) asNumber) >= 1980)
        ifTrue: [
            Grid new
                columns: 3;
                rows: 2;
                columnWidths: 'auto,*,auto';
                rowHeights: 'auto,auto';
                add: (Card new width: 44; height: 44; row: 0; column: 0; rowSpan: 2; yourself);
                add: (Label new text: ((item at: #name) asString); row: 0; column: 1; yourself);
                add: (Label new text: ((item at: #dateOfBirth) asString); row: 0; column: 2; rowSpan: 2; verticalAlignment: #center; yourself);
                add: (Label new text: ((item at: #location) asString); row: 1; column: 1; yourself);
                yourself
        ]
        ifFalse: [
            Grid new
                columns: 3;
                rows: 2;
                columnWidths: 'auto,*,auto';
                rowHeights: 'auto,auto';
                add: (Card new width: 44; height: 44; row: 0; column: 0; rowSpan: 2; yourself);
                add: (Label new text: ((item at: #name) asString); row: 0; column: 1; yourself);
                add: (Label new text: ((item at: #dateOfBirth) asString); row: 0; column: 2; rowSpan: 2; verticalAlignment: #center; yourself);
                add: (Label new text: ((item at: #location) asString); row: 1; column: 1; yourself);
                yourself
        ]
]
```

## Host / emitter notes

- Valid rows use the green template. Rows born before the year use the red template.
- `{Binding DateOfBirth, StringFormat='{0:d}'}` shows the en-US short date seeded from `DateTime`.
- The icon tile and the date span both Auto rows. Live `GridSpanSlot` keeps Auto-column width and ignores the spanned height, so the tile does not cover the name and the date stays on one line.
