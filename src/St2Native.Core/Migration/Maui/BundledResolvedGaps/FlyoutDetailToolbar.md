# Flyout detail ToolbarItems

- **Status:** Resolved — a FlyoutPage whose empty Detail is filled from `InitializeAsync` `NavigateToAsync&lt;HomeViewModel&gt;` shows the Home `ToolbarItems` on the flyout page key (`mainView`).
- **Message:** Toolbar icons were keyed only to `homeView`, so booked Home on `mainView` hid the OpenDoor key.

## Implemented Smalltalk

```smalltalk
(name = 'mainView') ifTrue: [
    ^ HorizontalStack new spacing: 0; dock: #right;
        add: (Image new source: 'ic_card.png'; width: 24; height: 24; margin: '16,16,16,16'; verticalAlignment: #center; onTap: [ dispatch value: #openDoor ]; yourself);
        yourself
].
```
