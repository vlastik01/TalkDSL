# TalkDSL — MAUI custom `ColorTo` (page BackgroundColor)

- **Category:** `Animation`
- **Status:** Resolved — Live host `#colorTo` + remigrate emitter (`BotAnimDemo=colorPage`).
- **Source:** Animations sample `CustomAnimationPage` (`this.ColorTo(from, random, c => BackgroundColor = c)`, length 250).

## Remigrate path

1. Scanner sets `page.BotAnimDemo = "colorPage"` when code-behind matches `.ColorTo(`.
2. Emitter stores `#pageBackground` / `#animTargetHex`, emits `#clickedAsync` → `Random rgbHex` + `Cmd animate: #pageBg`, then `#colorPageDone` commits the hex.
3. Root view gets `animationKey: #pageBg` + `animate:` `#colorTo` spec; transparent demo surface shows the page color behind the rocket.

## Contract

`MauiBehaviorRemigrateContracts` subject `ColorTo`.
