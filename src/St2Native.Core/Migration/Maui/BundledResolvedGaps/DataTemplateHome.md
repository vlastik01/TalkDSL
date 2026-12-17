# Migration gap — Data templates gallery home

- **Category:** `Navigation`
- **Source:** BindableLayout `DemoInfo` list on the data templates MainPage
- **Status:** Resolved
- **Message:** Home cards use Material glyphs and the tile color from the item template.

## Implemented Smalltalk

Code-behind `new("Title", "Desc", MaterialIcons.Glyph, typeof(Page))` rows emit tappable gallery cards. Glyph names map to Material Icons Round. When the template tile uses `Background="{StaticResource Violet}"`, every card uses `#7C5CFF`.

```smalltalk
onTap: [ dispatch value: #{ #type -> #pushPage. #value -> #withoutDataTemplate } ]
```

## Host / emitter notes

- `MaterialIcons.Notes`, `ViewList`, `Widgets`, and `AltRoute` emit their Round codepoints.
- Card tap pushes the destination page on the NavigationPage stack.
