# Migration gap — AvatarView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/ImageSources/GravatarImageSourcePage.xaml:97`
- **Message:** MAUI control <AvatarView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`GravatarImageSourcePageApp`) via declarative `Card` + `Label` composition (no Platforms/*.st). Subject `AvatarView` is shared across pages — remigrate/catalog reuse applies the same chrome pattern.

## Implemented Smalltalk

MAUI `AvatarView` (128×128, `CornerRadius`, border/`Stroke`) + `GravatarImageSource` → sized `Card` showing email until a real Image/Gravatar source is wired.

```smalltalk
"In update:model:"
#todoGap -> [ model ].

"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    width: 128;
    height: 128;
    cornerRadius: 32;
    borderColor: '#2196F3';
    backgroundColor: '#E3F2FD';
    padding: 8;
    add: (VerticalStack new
        spacing: 4;
        add: (Label new text: 'Avatar'; alignment: #center; fontSize: 14; bold; color: '#1565C0'; yourself);
        add: (Label new text: (model at: #email) asString; alignment: #center; fontSize: 10; color: '#1C1C1E'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer `Card` / `Image` + `cornerRadius:` / `borderColor:` over a custom AvatarView widget.
- Optional later: `Image source:` with Gravatar URL (MD5 email hash) via Http/Cmd; keep layout declarative.
- Sibling `AvatarView_*.md` gaps share this subject — they hide after remigrate once Status: Resolved is catalogued.

## Platforms / interop

None for this sample. Do not add Platforms/*.st for avatar chrome.
