# FocusBorderEffect / Entry focus border

**Status:** Resolved

## Semantics

- `borderColor:` = idle / unfocused stroke.
- `focusBorderColor:` = focused stroke (baked from `FocusBorderEffect.BorderColor`).
- When idle `borderColor:` is omitted or `#transparent` (MAUI `Entry` after `BorderStyle.None` / TipCalc Field), hosts draw **no** idle ring and a dark focus ring (`#1C1C1E`) unless `focusBorderColor:` is set.

## Implemented

```smalltalk
#behavior_FocusBorderEffect -> [
  "Declarative: TextField focusBorderColor: — Live / desktop / Android apply on GotFocus."
  ^ model
]
```
