# Migration gap — TouchBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/TouchBehavior/TouchBehaviorPage.xaml:51`
- **Message:** Custom Behavior 'TouchBehavior' on <HorizontalStackLayout> was hoisted to ViewModel stub #behavior_TouchBehavior.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Port platform drawing/handlers into Platforms/*.st or smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"Stub for MAUI Behavior TouchBehavior on <HorizontalStackLayout>."
"In view:dispatch: wire the control event, e.g.:"
"  onTap: [ dispatch value: #behavior_TouchBehavior ];"
#behavior_TouchBehavior -> [
    model at: #status putImmutable: 'TODO: implement TouchBehavior'.
].
```

## Host / emitter notes

Wire a widget event on <HorizontalStackLayout> (onTap:/onChange:/onSubmit:) that dispatches #behavior_TouchBehavior. Ensure LiveDesktop and emitters invoke the block.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#behavior_TouchBehavior -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].
#increaseTouchCount -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].

"In view:dispatch:"
"onTap: [ dispatch value: #behavior_TouchBehavior ] on the attached HorizontalStack/Card."
```

