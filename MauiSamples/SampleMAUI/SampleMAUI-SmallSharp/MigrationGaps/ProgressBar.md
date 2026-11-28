# Migration gap — ProgressBar

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/ProgressBarAnimationBehaviorPage.xaml:18`
- **Message:** MAUI control <ProgressBar> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: ProgressBar"
"MAUI control <ProgressBar> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label."
^ model
```

## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo0 -> [
    model at: #progress putImmutable: 0.0
].
#setTo50 -> [
    model at: #progress putImmutable: 0.5
].
#setTo100 -> [
    model at: #progress putImmutable: 1.0
].

"In view:dispatch:"
add: (HorizontalStack new
    spacing: 0;
    add: (Card new
        height: 8;
        width: 300;
        backgroundColor: '#E0E0E0';
        add: (Card new
            height: 8;
            width: ((model at: #progress) * 300);
            backgroundColor: '#1976D2';
            yourself);
        yourself);
    yourself).
```

