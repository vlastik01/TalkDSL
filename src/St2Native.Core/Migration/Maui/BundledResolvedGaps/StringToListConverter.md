# Migration gap — StringToListConverter

- **Category:** `Other`
- **Source:** `StringToListConverterPage` CollectionView ItemsSource + `StringToListConverter` (Separators `,` `.` `;`)
- **Message:** ItemsSource was bound to raw string instead of split substrings.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#labelText -> 'Item 1,Item 2,Item 3'.

add: (ListView new
    items: ((model at: #labelText) asString stringToListSeparators: #( ',' '.' ';' ));
    yourself).
```

## Host / emitter notes

- Interpreter: `stringToListSeparators:` (RemoveEmptyEntries, like MAUI sample SplitOptions).
- Emitter maps `ItemsSource` + `StringToListConverter` to that helper (default separators `,` `.` `;`).
