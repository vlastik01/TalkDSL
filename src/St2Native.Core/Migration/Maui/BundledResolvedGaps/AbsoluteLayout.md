# Migration gap — AbsoluteLayout

- **Category:** `Layouts`
- **Source:** MAUI `AbsoluteLayout` + `AbsoluteLayout.LayoutBounds` / `LayoutFlags`
- **Status:** Resolved (bundled catalog + Live/desktop host)
- **Message:** AbsoluteLayout is a first-class TalkDSL widget; children use `layoutBounds:` / `layoutFlags:`.

## Implemented Smalltalk

```smalltalk
AbsoluteLayout new
    minHeight: 280;
    add: (Label new
        text: 'AbsoluteLayout';
        layoutBounds: '0.25,0.25';
        layoutFlags: #positionProportional;
        yourself);
    yourself
```

ControlGallery AbsoluteLayoutDemoPage: store `#absOffset` / `#absTicks`, `Sub key: #absLayout every: 33 dispatch: #absTick`, and set both labels' bounds from the MAUI triangle wave `1 - Abs((t % 2) - 1)`.

## Host notes

Live Avalonia `AbsoluteLayout` → `Canvas` + proportional `Canvas.SetLeft/Top` when `layoutFlags: #positionProportional`. Emit from `TalkDSLMvuEmitter` (not a placeholder Label).
