# Migration gap — DataTrigger

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/MultiMathExpressionConverterPage.xaml:83`
- **Message:** DataTrigger on <Label> was hoisted to stub #trigger_DataTrigger.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Express the trigger condition as model state and style branches in view:dispatch:.

## Suggested Smalltalk

```smalltalk
"Stub for MAUI Behavior DataTrigger on <Label>."
"In view:dispatch: wire the control event, e.g.:"
"  onTap: [ dispatch value: #trigger_DataTrigger ];"
#trigger_DataTrigger -> [
    model at: #status putImmutable: 'TODO: implement DataTrigger'.
].
```

## Host / emitter notes

Wire a widget event on <Label> (onTap:/onChange:/onSubmit:) that dispatches #trigger_DataTrigger. Ensure LiveDesktop and emitters invoke the block.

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

