# Migration gap — CardView

- **Category:** `Other`
- **Source:** MAUI custom `CardView` / `CardViewUI` with `ControlTemplate`
- **Status:** Resolved
- **Message:** Templated cards expand to the ControlTemplate visual.

## Implemented Smalltalk

`MauiControlTemplateHoister` clones the page `ControlTemplate` (or the ContentView XAML default), bakes `TemplateBinding` and TemplatedParent bindings from the card instance, and emits the resulting `Card` tree. BindableLayout `ItemTemplate` resources expand the same way, and each row reads the item dictionary.

```smalltalk
"view:dispatch: — one expanded card"
add: (Card new
    padding: 16;
    cornerRadius: 20;
    add: (Label new text: 'John Doe'; fontSize: 20; bold; yourself);
    yourself).
```

## Host / emitter notes

- Implicit `Style TargetType="CardView"` `ControlTemplate` setters apply when the instance omits `ControlTemplate`.
- ControlTemplate keys stay page-local. A later page that reuses `CardViewControlTemplate` does not replace an earlier page's template.
- `Border.Shadow` on the template emits `shadowColor:` / `shadowOpacity:` / `shadowRadius:` / `shadowOffset:`.
- `HeaderFooterPage` wraps page content in the page `ControlTemplate`; `ContentPresenter` is the original page body. `#changeTheme` toggles `#originalTemplate`. Star header/body/footer rows use `spacing: 0`.
- `HyperlinkLabel` emits `underline` and `#openUrl`.
- BindableLayout people rows keep the page template, including `Delete` → `#deletePerson` with `(item at: #name)`.
