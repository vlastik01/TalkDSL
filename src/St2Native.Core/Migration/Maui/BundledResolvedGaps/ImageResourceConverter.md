# Migration gap — ImageResourceConverter

- **Category:** `Other`
- **Source:** `ImageResourceConverterPage` Images bound through `ImageResourceConverter`
- **Message:** Empty Image widgets; embedded resource IDs not mapped to assets.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#xamarinImageResource -> 'XCT.png'.
#mauiImageResource -> 'MCT.png'.

"In view:dispatch:"
add: (Image new
    source: ((model at: #xamarinImageResource) asString asImageResourceFileName);
    width: 150; height: 150; alignment: #end; yourself).
add: (Image new
    source: ((model at: #mauiImageResource) asString asImageResourceFileName);
    width: 150; height: 150; alignment: #start; yourself).
```

## Host / emitter notes

- Copy `XCT.png` / `MCT.png` into project `Assets/` (from MAUI `Resources/Embedded/`).
- Interpreter: `asImageResourceFileName` strips `…Embedded.XCT.png` → `XCT.png`.
- Live host resolves Assets leaf names (also accepts full embedded ids).
- Emitter: `ImageResourceConverter` Source bindings → `asImageResourceFileName` + XCT/MCT defaults.
