# Migration gap — GravatarImageSource

- **Category:** `Other`
- **Source:** `GravatarImageSourcePage` Image/Button/ImageButton/AvatarView + Email/DefaultImage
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

add: (Button new
    text: 'Button';
    imageSource: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    imageWidth: 56;
    imageHeight: 56;
    alignment: #stretch;
    animateOnTap: Anim fadePulse;
    yourself).

add: (ImageButton new
    source: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    width: 72;
    height: 73;
    yourself).

add: (AvatarView new
    source: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    width: 128;
    height: 128;
    cornerRadius: '32,0,0,32';
    borderWidth: 2;
    borderBrushStart: 'Blue';
    borderBrushEnd: 'Red';
    yourself).
```

## Host / emitter notes

- Interpreter: `gravatarUrlDefault:` (MD5 email + `d=` default image; empty email keeps `d=` so Default Image switches).
- Start with empty Email — Gravatar ignores `d=` when the address already has an avatar (e.g. `dsiegel@avantipoint.com`).
- Parser stamps `ssGravatar*` from nested Source/ImageSource; emitter emits `source:` (Image/ImageButton/AvatarView) or `imageSource:` (Button).
- Prefer `Picker new` for Default Image (not ListView).
- Button ImageSource defaults to ~48px; ImageButton is first-class; AvatarView paints stroke chrome.
