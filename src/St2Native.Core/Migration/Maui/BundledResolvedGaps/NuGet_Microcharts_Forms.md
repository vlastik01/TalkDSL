# Migration gap — NuGet:Microcharts.Forms

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microcharts.Forms
- **Message:** External NuGet package 'Microcharts.Forms' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`<microcharts:ChartView Chart="{Binding X}"/>` emits `DoughnutChart new slices: (model at: #x)`. The view model's `Chart` (built from `ChartEntry` Label/Value/Color) becomes a list of `#{ #title -> … . #value -> … . #color -> … }` dictionaries filled in `update:model:`.

## Host / emitter notes

- Microcharts bar/line/radial-gauge styles all render as the built-in doughnut; custom SkiaSharp `DrawContent` overrides are not ported.
- Subject must stay `NuGet:Microcharts.Forms` so `MatchesResolved` demotes the migrate diagnostic.
