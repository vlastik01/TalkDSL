# Migration gap — ImageButton

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/IconTintColorBehaviorPage.xaml:91`
- **Message:** MAUI control <ImageButton> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: ImageButton"
"MAUI control <ImageButton> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label."
^ model
```

## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

```smalltalk
"In view:dispatch:"
add: (Button new
    text: (model at: #toggleableImageSource) asString;
    padding: 10;
    cornerRadius: 8;
    backgroundColor: '#1976D2';
    foregroundColor: '#FFFFFF';
    onTap: [ dispatch value: #toggleImageButton ];
    yourself).
```

