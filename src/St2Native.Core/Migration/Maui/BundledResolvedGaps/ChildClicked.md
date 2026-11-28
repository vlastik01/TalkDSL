# Migration gap — ChildClicked

- **Category:** `Other`
- **Source:** MAUI `TouchBehaviorViewModel.ChildClicked` (`DisplayAlertAsync`)
- **Message:** Unsupported C# statement: `DisplayAlertAsync("Child Clicked", token);`
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ChildClicked_*` share subject.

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

- Prefer `#childClicked` + `#status` over `smallsharp.interop.json` for sample parity.
- Parent/child touch routing stays declarative (`onTap:` on nested `Card`/`Label`).