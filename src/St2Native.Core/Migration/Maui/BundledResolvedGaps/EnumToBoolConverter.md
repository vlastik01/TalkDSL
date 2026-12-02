# Migration gap — EnumToBoolConverter

- **Category:** `Other`
- **Source:** `EnumToBoolConverterPage` Picker + `IsVisible` via `EnumToBoolConverter`
- **Message:** Empty ListView stub; all labels always visible.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#platforms -> ('' mauiDevicePlatformNames).
#selectedPlatform -> ('' mauiDefaultDevicePlatform).

"In update:model:"
#selectPlatform -> [
    model at: #selectedPlatform putImmutable: (msg at: #value) asString
].

"In view:dispatch:"
| platform |
platform := (model at: #selectedPlatform) asString.
add: (Picker new
    items: (model at: #platforms);
    selectedItem: platform;
    onSelect: [ :item | dispatch value: #{ #type -> #selectPlatform. #value -> item asString } ];
    yourself).
add: (Label new
    text: 'This text is visible when the Picker value is Android or iOS.';
    visible: (platform enumToBoolTrueValues: #( 'Android' 'iOS' ));
    yourself).
add: (Label new
    text: 'This text is visible when the Picker value is MacCatalyst or WinUI.';
    visible: (platform enumToBoolTrueValues: #( 'MacCatalyst' 'WinUI' ));
    yourself).
add: (Label new
    text: 'This text is visible when the Picker value is WinUI.';
    visible: (platform enumToBoolTrueValues: #( 'WinUI' ));
    yourself).
```

## Host / emitter notes

- First-class TalkDSL `Picker` → Avalonia `ComboBox`.
- Host `visible:` → `Control.IsVisible` (MAUI IsVisible collapse).
- Interpreter: `mauiDevicePlatformNames`, `mauiDefaultDevicePlatform`, `enumToBoolTrueValues:`.
- Emitter maps `StaticResource MobileConverter` / `DesktopConverter` / `PlatformConverter` TrueValues.
