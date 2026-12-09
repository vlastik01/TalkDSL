# TalkDSL — MAUI `RotateToAsync` + hop (`TranslateToAsync`)

- **Category:** `Animation`
- **Status:** Resolved — Live host + remigrate emitter (`BotAnimDemo=rotate`).
- **Source:** Animations sample `RotatePage` (`RotateToAsync(360)` ∥ `TranslateToAsync(0,-50)` then land).

## Remigrate path

1. Scanner sets `page.BotAnimDemo = "rotate"` when code-behind contains `RotateToAsync`.
2. `TalkDSLMvuEmitter` emits `#animPhase` / `#clickedAsync` / `#botAnimLand` / `#botAnimDone` + Image `animationKey: #botImg` with `#parallel` / `#sequence` of `#rotateTo` + `#translateTo`.
3. Live host plays those kinds via `Cmd animate:` → `PlayWidgetAnimationCoreAsync`.

## Contract

`MauiBehaviorRemigrateContracts` subject `RotateToAsync` (Shared substrings + update branches).
