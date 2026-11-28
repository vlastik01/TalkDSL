# Migration gap — Ellipse

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/TouchBehavior/TouchBehaviorPage.xaml:247`
- **Message:** MAUI control <Ellipse> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: Ellipse"
"MAUI control <Ellipse> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label."
^ model
```

## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

```smalltalk
"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    width: 48;
    height: 48;
    cornerRadius: 24;
    backgroundColor: '#2196F3';
    alignment: #center;
    yourself).
```

