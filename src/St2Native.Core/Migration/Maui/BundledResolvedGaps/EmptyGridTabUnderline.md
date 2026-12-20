# Migration gap — EmptyGridTabUnderline

- **Category:** `Layout`
- **Source:** Booking hotel tabs — empty `Grid` with `BackgroundColor`, `HeightRequest` 1 or 2, `VerticalOptions=End`
- **Message:** Empty filled Grid flattened to a stretching stack and covered the tab label.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
add: (Card new
    height: 1;
    backgroundColor: '#F4F5F5';
    verticalAlignment: #end;
    borderThickness: 0;
    padding: 0;
    yourself).
add: (Card new
    height: 2;
    margin: '24,1';
    backgroundColor: '#378D93';
    verticalAlignment: #end;
    borderThickness: 0;
    padding: 0;
    yourself).
```

## Host / emitter notes

- Empty `Grid` with `BackgroundColor` or `HeightRequest` emits as `Card`.
- Keep `height:` and `verticalAlignment: #end` so Live Overlay does not stretch the bar over the tab text.
