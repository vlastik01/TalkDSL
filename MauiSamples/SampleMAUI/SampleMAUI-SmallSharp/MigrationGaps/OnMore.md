# Migration gap — OnMore

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/UpdatingPopupViewModel.cs:48`
- **Message:** Complex conditional statement: `if (Application.Current?.Windows[0].Page is not Page currentPage) 		{ 			throw new InvalidOperati...`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: OnMore"
"Complex conditional statement: `if (Application.Current?.Windows[0].Page is not Page currentPage) 		{ 			throw new InvalidOperati...`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#onMore -> [
    model at: #status putImmutable: 'OnMore: nested UpdatingPopup (MVU stub)'
].
#todoGap -> [
    model at: #status putImmutable: 'Popup navigation stubbed — no Application.Current in MVP'
].
```

