# Migration gap — DrawingView

- **Category:** `Other`
- **Source:** MAUI `<DrawingView>`
- **Message:** MAUI control <DrawingView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Card canvas + `#lines` `ListView` (see `AddNewLineCommand` catalog).

```smalltalk
"In update:model:"
#todoGap -> [ model ].

"In view:dispatch:"
add: (Card new
    width: 200;
    height: 200;
    backgroundColor: '#FFFFFF';
    borderColor: '#9E9E9E';
    padding: 4;
    add: (Label new text: 'Draw here (MVP)'; alignment: #center; color: '#757575'; yourself);
    yourself);
add: (ListView new items: (model at: #lines); spacing: 8; yourself);
```

## Host / emitter notes

- Prefer declarative MVU in `DrawingViewPageApp` over Platforms/*.st.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
