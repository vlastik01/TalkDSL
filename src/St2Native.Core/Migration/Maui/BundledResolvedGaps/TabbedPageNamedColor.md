# Migration gap — TabbedPage NamedColor

- **Category:** `Pages`
- **Source:** MAUI `TabbedPageDemoPage` + `NamedColor` ItemsSource (ControlGallery)
- **Message:** Bottom `TabBar` (Red/Green/Blue/Yellow) + selected page swatch / RGB / HSL; selection pill slides like MAUI.
- **Status:** Resolved (catalog `TabBar` + Live `LiveTabBarControl`; shell docks `TabBar` `#bottom` under `fillHeight:`).

## Implemented Smalltalk

```smalltalk
^ DockPanel new
    fillHeight: true;
    add: (TabBar new
        items: (model at: #tabbedTabs);
        selectedItem: (model at: #tabbedColorName) asString;
        selectedColor: '#512BD4';
        unselectedColor: '#6B6682';
        onSelect: [ :item | dispatch value: #{ #type -> #selectTab. #value -> item } ];
        dock: #bottom;
        yourself);
    add: (self pageBody: model);
    yourself.
```

`#selectTab` updates `#tabbed*` color keys, sets `#tabbedNav` to `#push`/`#pop` from index order, and `Cmd animate: #tabbedBody` so the page body slides like NavigationPage.

## Host / emitter notes

- **HOST_PARITY: TabBarSelectionSlide** — Live `LiveTabBarControl` matches **Mac Catalyst MAUI** TabbedPage: floating off-white capsule (inset, rounded, hairline + shadow), equal tab slots, light-gray selection thumb that slides 280ms, `SelectedTabColor` on the icon only, `BarTextColor` (`#17151F`) on labels; MaterialIcons Circle via workspace fonts (ellipse fallback). Patch `TabBar` in place across MVU rebuilds so the thumb can animate.
- Do **not** remigrate as mid-page Card chips without `fillHeight:` + `dock: #bottom`.
- In a gallery shell with a top nav, dock `TabBar` on the **same** `fillHeight:` DockPanel as the nav (sibling `#bottom`), not only inside a nested page DockPanel — otherwise the bar can sit mid-scroll.
- Seed with `'' mauiTabbedNamedColors` (Red/Green/Blue/Yellow order).
- Gallery `#openControl` must `seedTabbedModel:` (dedicated `#tabbed*` keys).
