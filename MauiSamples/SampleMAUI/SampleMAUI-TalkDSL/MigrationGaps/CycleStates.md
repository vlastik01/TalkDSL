# Migration gap — CycleStates

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Layouts/StateContainerViewModel.cs:42`
- **Message:** Unsupported C# statement: `CurrentState = StateKey.Loading;`
- **Status:** Resolved (bundled TalkDSL catalog + `~/.talkdsl/maui-resolved-gaps/`). Documented for `StateContainerPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

MAUI auto-cycles Loading → Success → Anything → default with 2s delays (`Cmd delay:` + `#sampleMsg`).
See bundled catalog `BundledResolvedGaps/CycleStates.md` / `StateContainerPageApp`.

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

TalkDSL MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/CycleStates.md`).
