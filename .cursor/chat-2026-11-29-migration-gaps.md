# Chat compress — MAUI migration gaps (29 Nov 2026)

Source chat: why gap files exist, ActivityIndicator `_2`/`_3`, token burn, stale ActivityIndicator agent prompt.

## Gap files vs auto-prompt

Migrator (`MauiGapSuggestionBuilder`) is **deterministic / offline**. It writes `MigrationGaps/*.md` + `MIGRATION_REPORT.md` and SmalltalkBrowser **Copy Smalltalk / Copy agent prompt**.

Paste-into-Cursor is **v1 by design**, not a technical limit:

- No LLM during migrate (stable, reviewable).
- Human picks which gaps to implement (NuGet / Effects / Platforms are incomplete).
- Browser is a separate Avalonia app — cannot launch Cursor by itself.
- One gap file = durable work item (report, list, open, prompt pack).

**Out of v1:** in-process LLM, auto-patch `Shared/*.st`, auto-start a Cursor agent.

Gaps → files → optional paste. Gaps → prompt automatically would be a later “Ask agent” button.

## `ActivityIndicator`, `_2`, `_3`

Same **control type**, three **occurrences**. `_2`/`_3` come from `UniqueFileName` so markdown files don’t overwrite. Not three widgets.

Fix **ActivityIndicator once** (migrator + host/emitters). Do not implement `_2`/`_3` separately. Still check each file’s **Source** for different bindings (`IsRunning`, `Color`, …).

## Do I burn tokens on MAUI → TalkDSL migrate?

**No.** `MauiMigrator` is CLI/Browser .NET. Tokens only if you paste an agent prompt or ask Cursor to implement a gap.

## Stale prompt: ActivityIndicator as Other / `#todoGap`

Pasted pack (CommunityToolkit ByteArrayToImageSourceConverterPage.xaml:33):

- Category **Other**, message `#todoGap`.
- That is an **old migrate**: `<ActivityIndicator>` was unsupported; builder fell through because the message didn’t match Handler/control heuristics.

**Current migrator:** `SmallSharpMvuEmitter` composes ActivityIndicator as busy `Label` + `opacity:` from `IsRunning`/`IsVisible`. Diagnostic is **Info**, not Gap. Test: `tests/St2Native.Core.Tests/MauiActivityIndicatorMigrationTests.cs`.

**Do not** spend agent tokens on that prompt. Re-migrate (or delete old `MigrationGaps/ActivityIndicator*.md`). Expect `Downloading…` + `opacity:` / `isDownloadingImage`, not `[Unsupported MAUI control: ActivityIndicator]`.

## Code pointers

- `src/St2Native.Core/Migration/Maui/MauiGapSuggestionBuilder.cs` — templates, `WriteGapFiles`, `AgentPromptFor`, `UniqueFileName`
- `src/St2Native.Core/Migration/Maui/SmallSharpMvuEmitter.cs` — `EmitActivityIndicatorAsBusyLabel`
- `src/SmalltalkBrowser/ViewModels/SystemBrowserViewModel.cs` — Migration Gaps tab / copy commands
