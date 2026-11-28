# Migration gap — ChildClicked

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/TouchBehavior/TouchBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `DisplayAlertAsync("Child Clicked", token);`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/ChildClicked.md`; apply in Shared `CommunityToolkitMauiSample.st` — `TouchBehaviorPageApp` (`#childClicked`)). Sibling `ChildClicked_*` gaps share subject.

## Implemented Smalltalk

Map alert commands to MVU `#status` (Live Desktop / samples show status text instead of native `DisplayAlert`).

```smalltalk
"In update:model: — TouchBehaviorPageApp"
#childClicked -> [
    model at: #status putImmutable: 'Child Clicked'
].

"In view:dispatch: — wire nested tappable child"
onTap: [ dispatch value: #childClicked ];
add: (Label new text: (model at: #status) asString; yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/ChildClicked.md` when remigrating other projects.
