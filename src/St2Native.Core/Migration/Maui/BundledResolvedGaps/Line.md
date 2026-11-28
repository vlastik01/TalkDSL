# Migration gap — Line

- **Category:** `Other`
- **Source:** MAUI Shapes `Line` (separators in toolkit samples)
- **Message:** No first-class Line/Shape widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Line_*` share subject.

## Implemented Smalltalk

MAUI horizontal/vertical `Line` → thin `Spacer` or `Card` rule (1–2 pt) with stroke color.

```smalltalk
"In view:dispatch: (replaces [Unsupported MAUI control: Line])"
add: (Spacer new
    height: 1;
    minLength: 1;
    alignment: #stretch;
    backgroundColor: '#CCCCCC';
    yourself).
```

## Host / emitter notes

- Optional emitter: map `<Line>` to `Spacer` rule; hand-fixes use the composition above.
- No Platforms/*.st for shape geometry in MVP samples.