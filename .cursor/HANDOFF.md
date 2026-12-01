# Handoff — SampleMAUI Live (29 Nov 2026)

Continue MAUI→TalkDSL SampleMAUI Live parity. No PRs unless asked. Shared `.st` is hand-tuned truth; remigrate with caution.

## Locked host (C# — restart SmalltalkBrowser after rebuild)
- **Flyout = Overlay only** (never Inline ≥720). Rule: `.cursor/rules/smallsharp-flyout.mdc`
- **TextField:** pin declared/white surface on hover/focus. Never `Nesting()` styles (throws, kills Menu/list taps). Re-assert Background on pointer/focus.
- **Label + `animateOnTap:`:** scale/fade only, no gray hover. If also `onTap:`, **finish animation then dispatch** (rebuild was killing the pulse).
- **TextField tap:** `AddHandler(PointerPressedEvent, Tunnel, handledEventsToo: true)`.

## TalkDSL reuse
- `MauiSamples/SampleMAUI/SampleMAUI-SmallSharp/Shared/Anim.st` — `Anim scalePulse`, `scaleTo:ms:`, `fadePulse`, etc.
- AnimationBehavior page uses `Anim`. Copy `Anim.st` into other projects. Catalog: `BundledResolvedGaps/Anim.md`
- Do **not** invent widget colors unless asked.

## Rules to keep
`talkdsl-host-chrome.mdc`, `talkdsl-mvu-animation.mdc`, `smallsharp-flyout.mdc`, `smallsharp-dsl.mdc`, `maui-migration-generic-fixes.mdc`

## Generic migration fixes (required)
Every Live/parity fix must land in host / hoister / emitter / `BundledResolvedGaps` / `MauiBehaviorRemigrateContracts` + contract tests so **other MAUI apps** inherit it on remigrate. Shared-only hand patches are incomplete. See `maui-migration-generic-fixes.mdc`, `BundledResolvedGaps/GAP_AUTOMATION.md`.

## Likely next
More SampleMAUI Live vs MAUI gaps; keep Overlay + declared colors + Anim helpers.
