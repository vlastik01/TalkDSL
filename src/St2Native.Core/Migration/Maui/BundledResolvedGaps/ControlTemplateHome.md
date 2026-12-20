# Migration gap — ControlTemplate gallery home

- **Category:** `Navigation`
- **Source:** MAUI `DemoInfo` BindableLayout lists (`ControlDemos`, `PageDemos`, `Demos`)
- **Status:** Resolved
- **Message:** Gallery rows emit as tappable cards.

## Implemented Smalltalk

Five-argument `new("Title", "Desc", MaterialIcons.Link, typeof(Page), ControlAccent)` rows fill the BindableLayout whose `ItemsSource` matches that list. Push/pop apps dispatch `#pushPage`. `NavigationPage.HasNavigationBar="False"` hides the shell bar through `hidesNavBar:`.

```smalltalk
#pushPage -> [
    | dest next |
    dest := msg at: #value.
    next := model at: #stack putImmutable: (stack addImmutable: dest).
    NavStackChrome withNav: #push model: next
].
```

## Host / emitter notes

- Icon tiles use `fontFamily: 'MaterialIcons'` and the Material Icons Round codepoint.
- Control lists use Violet `#7C5CFF`. Page lists use Teal `#0D9488`.
- Each demo card is a Grid `columnWidths: 'auto,*,auto'` so the chevron sits on the trailing edge.
- The trailing chevron uses `alignment: #center`, the same as the MAUI Icon style (`HorizontalTextAlignment` Center, `VerticalTextAlignment` Center).
- `margin: '0,0,-5,0'` pulls that chevron to the MacCatalyst inset. Padding 14 alone leaves the Material glyph farther from the card edge than the MAUI card.
- Hero `Ellipse` decorations stay in an `Overlay` behind the banner copy, with the XAML `Margin` so the card clips the circles.
- A Grid child with `alignment: #start` stays content-sized. The fundamentals chip does not stretch across the star column.
