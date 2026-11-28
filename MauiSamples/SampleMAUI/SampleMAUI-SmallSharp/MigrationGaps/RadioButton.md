# Migration gap — RadioButton

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/StatusBarBehaviorPage.xaml:143`
- **Message:** No RadioButton widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `RadioButton_*` share subject.

## Implemented Smalltalk

Mutually exclusive choice via `#statusBarStyle` (`#LightContent`, `#DarkContent`, `#Default`) and three `Button`s (or `Switch` only when a single bool).

```smalltalk
"In init:"
^ #{
    #statusBarStyle -> #Default.
    #isLightContentChecked -> false.
    #isDarkContentChecked -> false.
    #isDefaultChecked -> true
}.

"In update:model:"
#setStatusBarStyle -> [
    | style |
    style := msg at: #value.
    model
        at: #statusBarStyle putImmutable: style;
        at: #isLightContentChecked putImmutable: (style == #LightContent).
        "… sync other flags …"
].

"In view:dispatch:"
add: (HorizontalStack new
    spacing: 15;
    add: (Button new text: 'LightContent'; onTap: [ dispatch value: #{ #type -> #setStatusBarStyle. #value -> #LightContent } ]; yourself);
    add: (Button new text: 'DarkContent'; onTap: [ dispatch value: #{ #type -> #setStatusBarStyle. #value -> #DarkContent } ]; yourself);
    add: (Button new text: 'Default'; onTap: [ dispatch value: #{ #type -> #setStatusBarStyle. #value -> #Default } ]; yourself);
    yourself).
```

## Host / emitter notes

- Prefer button group + one model key over custom RadioButton widget.
- Optional: highlight selected button via `backgroundColor:` from model.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/RadioButton.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
