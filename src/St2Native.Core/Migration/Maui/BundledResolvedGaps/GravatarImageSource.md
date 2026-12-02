# Migration gap — GravatarImageSource

- **Category:** `Other`
- **Source:** `GravatarImageSourcePage` Image/Button/AvatarView + Email/DefaultImage
- **Message:** Nested GravatarImageSource not lowered to TalkDSL Image source URLs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#email -> 'dsiegel@avantipoint.com'.
#defaultGravatarSelected -> 'MysteryPerson'.
#defaultGravatarItems -> #( 'MysteryPerson' 'FileNotFound' 'Identicon' 'MonsterId' 'Retro' 'Robohash' 'Wavatar' 'Blank' ).

add: (Image new
    source: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    width: 128;
    height: 128;
    yourself).
```

## Host / emitter notes

- Interpreter: `gravatarUrlDefault:` (MD5 email + `d=` default image).
- Parser stamps `ssGravatar*` from nested Source/ImageSource; emitter emits `source:`.
