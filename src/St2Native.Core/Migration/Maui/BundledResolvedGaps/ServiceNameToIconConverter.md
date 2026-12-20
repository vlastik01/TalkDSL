# Migration gap — ServiceNameToIconConverter

- **Category:** `Other`
- **Source:** `ServiceItemTemplate` Image `Source="{Binding Name, Converter=ServiceNameToIconConverter}"`
- **Message:** Image source was the service name, so Live showed a gray filename box.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
Image new
    source: ((item at: #name) asString asServiceIcon);
    height: 60;
    aspectFit;
    yourself.
```

## Host / emitter notes

- Interpreter / Native runtimes: `asServiceIcon` maps the MAUI converter names, plus fake-hotel aliases `Free Wi-Fi`, `Pool`, and `Jacuzzi`.
- Returns a leaf asset such as `ic_wifi.png`.
