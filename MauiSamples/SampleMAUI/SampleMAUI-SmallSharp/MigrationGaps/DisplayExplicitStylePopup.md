# Migration gap — DisplayExplicitStylePopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:22`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new ExplicitStylePopup();`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: DisplayExplicitStylePopup"
"Local declaration uses unsupported C# expression: `var popup = new ExplicitStylePopup();`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayExplicitStylePopup -> [
    model at: #status putImmutable: 'Explicit style popup (MVU overlay stub)'
].
```

