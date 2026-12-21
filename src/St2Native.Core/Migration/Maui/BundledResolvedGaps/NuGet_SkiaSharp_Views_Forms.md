# Migration gap — NuGet:SkiaSharp.Views.Forms

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference SkiaSharp.Views.Forms
- **Message:** External NuGet package 'SkiaSharp.Views.Forms' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

`SKCanvasView` remigrates as a transparent overlay (`BundledResolvedGaps/SKCanvasView.md`). The SkiaSharp package itself is not linked into TalkDSL.

## Host / emitter notes

- Subject must stay `NuGet:SkiaSharp.Views.Forms`.
