# Migration gap — DisplayImplicitStylePopup

- **Category:** `Other`
- **Source:** MAUI `StylePopupViewModel.DisplayImplicitStylePopup` (`new ImplicitStylePopup()`)
- **Message:** Unsupported local `new ImplicitStylePopup()` + `ShowPopupAsync`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DisplayImplicitStylePopup_*` share subject.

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

- Prefer declarative overlay `Card` over Platforms/*.st or popup service interop.