# Migration gap — Polygon

- **Category:** `Shapes`
- **Source:** MAUI Shapes `Polygon` (ControlGallery PolygonDemoPage)
- **Message:** First-class Polygon widget with points + fill/stroke (not Path pentagon stand-in).
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Polygon_*` share subject.

## Implemented Smalltalk

MAUI geometric `Polygon` (Points + Fill + Stroke) → TalkDSL `Polygon`:

```smalltalk
"In view:dispatch: (ControlGallery PolygonDemo / remigrate EmitPolygonStandIn)"
add: (Polygon new
    points: '0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200, 144 48';
    fill: '#7C5CFF';
    stroke: '#F59E0B';
    strokeThickness: 3;
    alignment: #center;
    verticalAlignment: #center;
    yourself).
```

Colors.xaml `Violet` → `#7C5CFF`, `Amber` → `#F59E0B`.

## Host / emitter notes

- **HOST_PARITY: PolygonShape** — Live + desktop Avalonia `Shapes.Polygon`; Swift `Path` fill+stroke; Kotlin `Canvas` `drawPath`.
- DemoSurface Card uses `minHeight: 180` (MAUI DemoSurface MinimumHeightRequest).
- Title1 uses primary text `#17151F` / Lead secondary `#5B5670` (MAUI Styles).
