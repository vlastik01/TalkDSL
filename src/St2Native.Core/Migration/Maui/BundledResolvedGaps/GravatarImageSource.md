# Migration gap — GravatarImageSource

- **Category:** `Other`
- **Source:** `GravatarImageSourcePage` Image/Button/AvatarView + Email/DefaultImage
- **Message:** Nested GravatarImageSource not lowered to TalkDSL Image source URLs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#email -> ''.
#defaultGravatarSelected -> 'MysteryPerson'.
#defaultGravatarItems -> #( 'MysteryPerson' 'FileNotFound' 'Identicon' 'MonsterId' 'Retro' 'Robohash' 'Wavatar' 'Blank' ).

add: (Image new
    source: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    width: 128;
    height: 128;
    yourself).
```

## Host / emitter notes

- Interpreter: `gravatarUrlDefault:` (MD5 email + `d=` default image; empty email keeps `d=` so Default Image switches).
- Start with empty Email — Gravatar ignores `d=` when the address already has an avatar (e.g. `dsiegel@avantipoint.com`).
- Parser stamps `ssGravatar*` from nested Source/ImageSource; emitter emits `source:`.
- Prefer `Picker new` for Default Image (not ListView).
