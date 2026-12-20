# Migration gap — Polyline

- **Category:** `Shapes`
- **Source:** MAUI Shapes `Polyline` (ControlGallery PolylineDemoPage)
- **Message:** First-class Polyline widget with points + stroke + Aspect (not Path stand-in).
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Polyline_*` share subject.

## Implemented Smalltalk

MAUI geometric `Polyline` (Points + Stroke + Aspect Uniform) → TalkDSL `Polyline`:

```smalltalk
"In view:dispatch: (ControlGallery PolylineDemo / remigrate EmitPolylineStandIn)"
add: (Polyline new
    points: '0,0 10,30 15,0 18,60 23,30 35,30 40,0 43,60 48,30 100,30';
    stroke: '#F43F5E';
    strokeThickness: 3;
    strokeLineJoin: #round;
    aspect: #uniform;
    width: 260;
    height: 160;
    alignment: #center;
    verticalAlignment: #center;
    yourself).
```

Colors.xaml `Rose` → `#F43F5E`.

## Host / emitter notes

- **HOST_PARITY: PolylineShape** — Live + desktop Avalonia `Shapes.Polyline` with `Stretch.Uniform`; Swift `Path` stroke; Kotlin `Canvas` `drawPath`.
- DemoSurface Card uses `minHeight: 180` (MAUI DemoSurface MinimumHeightRequest).
- Title1 uses primary text `#17151F` / Lead secondary `#5B5670` (MAUI Styles).
