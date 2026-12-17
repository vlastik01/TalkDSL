# Migration gap — PersonView

- **Category:** `Other`
- **Source:** MAUI `ContentView` used as a `DataTemplate` (PersonView)
- **Status:** Resolved
- **Message:** ContentView item templates expand to the view XAML.

## Implemented Smalltalk

`MauiControlTemplateHoister` replaces a `DataTemplate` whose root is a `ContentView` subclass with that view's visual tree. Bindings stay on the item, so each CollectionView row reads `Name`, `Age`, and `Location`.

```smalltalk
itemRow: item dispatch: dispatch [
    ^ Grid new
        columnWidths: 'auto,0.5*,0.2*,0.3*';
        add: (Label new text: ((item at: #name) asString); fontFamily: 'InterBold'; yourself);
        yourself
]
```

## Host / emitter notes

- The ContentView XAML is loaded from the project even though ContentView is not a page root.
- Fractional star columns (`0.5*`) emit a first-class `Grid` so the row keeps MAUI proportions.
