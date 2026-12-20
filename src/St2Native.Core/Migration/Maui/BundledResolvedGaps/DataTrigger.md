# Migration gap — DataTrigger

- **Category:** `Behavior`
- **Source:** MAUI `DataTrigger` on bindings / VSM
- **Message:** Hoisted stub `#trigger_DataTrigger` or flag key from binding path.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `DataTrigger_*` share subject.

## Implemented Smalltalk

Replace trigger `Setter` with model-derived style in `view:dispatch:` (conditional props) or refresh `#status` when the bound value changes.

```smalltalk
"In update:model: (MultiMathExpressionConverter sum example)"
#trigger_DataTrigger -> [
    | sum |
    sum := (model at: #x0) + (model at: #x1) + (model at: #x2).
    model at: #status putImmutable: ('DataTrigger: sum is ' , sum asString)
].

"In view:dispatch: prefer declarative match on model"
"Label color/visibility from (model at: #x0) + … >= threshold instead of MAUI Setter."
```

## Host / emitter notes

- Prefer MVU fields + widget props over `VisualStateManager` / Platforms/*.st.
- Boolean `DataTrigger` (`Value="True"`/`"False"`, no converter) hoists `DataTriggerBoolModelKey` / `DataTriggerBoolExpected` instead of a dead `*Trigger` flag; emitter rewrites single-`Text` Labels inline (`text: (((model at: #key) == true) ifTrue: [...] ifFalse: [...])`) and wraps multi-setter widgets in `ifTrue:ifFalse:`.
- `MapVisualSetterToCascade` supports `Text` in addition to color/size/opacity/layout setters.
- ControlGallery Switch `IsToggled` DataTrigger → see `SwitchIsToggledLabel.md`; CheckBox `IsChecked` DataTrigger → see `CheckBox.md` (`CheckBoxIsCheckedLabel` remigrate contract).