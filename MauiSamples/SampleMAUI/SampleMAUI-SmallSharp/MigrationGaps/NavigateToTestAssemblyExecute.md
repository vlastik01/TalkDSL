# Migration gap — NavigateToTestAssemblyExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/HomeViewModel.cs:109`
- **Message:** Complex conditional early return.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Pass selected assembly on the message; no-op when nil.

```smalltalk
"In update:model:"
#navigateToTestAssembly -> [
    | vm |
    vm := msg at: #value.
    (vm == nil) ifTrue: [ model ] ifFalse: [
        model
            at: #selectedAssembly putImmutable: vm asString;
            at: #status putImmutable: ('Navigate: ' , vm asString)
    ]
].

"In view:dispatch:"
add: (ListView new
    items: (model at: #testAssemblies);
    onSelect: [ :item | dispatch value: #{ #type -> #navigateToTestAssembly. #value -> item } ];
    yourself).
```

## Host / emitter notes

- Shell navigation is out of scope; status + `#selectedAssembly` documents intent.
- Guard matches MAUI null check before `NavigateTo`.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/NavigateToTestAssemblyExecute.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
