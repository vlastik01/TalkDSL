# Migration gap — DisplayImplicitStylePopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:15`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new ImplicitStylePopup();`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/DisplayImplicitStylePopup.md`; apply in Shared `CommunityToolkitMauiSample.st` — `StylePopupPageApp` (`#displayImplicitStylePopup`)). Sibling `DisplayImplicitStylePopup_*` gaps share subject.

## Implemented Smalltalk

Popup show → MVU overlay flag + styled `Card` chrome (no `Popup` host in MVP).

```smalltalk
"In init — StylePopupPageApp"
#popupVisible -> false.

"In update:model:"
#displayImplicitStylePopup -> [
    (model at: #popupVisible putImmutable: true)
        at: #status putImmutable: 'Implicit style popup shown'
].

#dismissPopup -> [
    model at: #popupVisible putImmutable: false
].

"In view:dispatch:"
onTap: [ dispatch value: #displayImplicitStylePopup ];
"Overlay when (model at: #popupVisible) == true:"
add: (Card new padding: 24; backgroundColor: '#1976D2';
    add: (Label new text: 'Implicit Style Popup'; foregroundColor: '#FFFFFF'; yourself);
    onTap: [ dispatch value: #dismissPopup ];
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/DisplayImplicitStylePopup.md` when remigrating other projects.
