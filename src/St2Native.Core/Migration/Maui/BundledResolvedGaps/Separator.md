# Migration gap — Separator

- **Category:** `Other`
- **Source:** `DataBindingDemos.Controls.Separator` (`BoxView` subclass)
- **Status:** Resolved
- **Message:** Separator is a 1px theme hairline.

## Implemented Smalltalk

```smalltalk
Card new
    height: 1;
    backgroundColor: '{AppThemeBinding Light=#E3E0EC, Dark=#353146}';
    borderThickness: 0;
    yourself
```

## Host / emitter notes

- `MauiDataBindingHoister` rewrites `<Separator>` to `BoxView` with `HeightRequest` 1 before emit.
