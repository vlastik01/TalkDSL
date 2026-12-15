# Migration gap — Line

- **Category:** `Shapes`
- **Source:** MAUI Shapes `Line` (ControlGallery LineDemoPage; toolkit separators)
- **Message:** First-class Line widget with x1/y1/x2/y2 + stroke (not Spacer).
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Line_*` share subject.

## Implemented Smalltalk

MAUI geometric `Line` (X1/Y1/X2/Y2 + Stroke) → TalkDSL `Line`:

```smalltalk
"In view:dispatch: (ControlGallery LineDemo / remigrate EmitLineStandIn)"
add: (Line new
    x1: 40;
    y1: 0;
    x2: 0;
    y2: 120;
    stroke: '#F43F5E';
    strokeThickness: 4;
    strokeLineCap: #round;
    alignment: #center;
    verticalAlignment: #center;
    yourself).
```

Thin decorative rules (toolkit separators without X1/Y2 geometry) may still use a 1–2 pt `Spacer` / `Card` bar.

## Host / emitter notes

- **HOST_PARITY: LineShape** — Live + desktop Avalonia `Shapes.Line`; Swift `Path` stroke; Kotlin `Canvas` `drawLine`.
- DemoSurface Card uses `minHeight: 180` (MAUI DemoSurface MinimumHeightRequest).
- Title1 uses primary text `#17151F` / Lead secondary `#5B5670` (MAUI Styles).
