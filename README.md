# TalkDSL                             

https://vlastik01.github.io/TalkDSL/

This repository ships **two products** that share one engine:

- **TalkDSL Studio** — Smalltalk-shaped MVU for Live preview and native iOS, Android, and desktop apps
- **Migration Dashboard** — Xamarin.Forms → ordinary .NET MAUI, with gaps, build, and deploy

Write declarative UI and deterministic `update:model:` logic in `.st` sources. The same app can be explored in the Live host, migrated from .NET MAUI, and emitted to Swift, Kotlin, or C#. A Xamarin.Forms app can stop at MAUI; TalkDSL is optional after that.

> Formerly developed as *TalkDSL* / *st2native*. The language and toolchain are TalkDSL; some package and solution names still say TalkDSL while the rename lands.

## What you get

- **MVU core** — `init`, `update:model:`, `view:dispatch:`, plus `Cmd` / `Sub` for effects
- **Canonical `AppIr` primitives & Roslyn guardrails** — language-neutral primitive contracts (`AppIrType`, `AppIrPrimitiveContract`) validated before emission, reflection-free Native AOT C# / Swift / Kotlin lowering, and Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`) enforcing closed-world dispatch and `render:` purity with `#line` source mapping
- **Live host** — Avalonia desktop preview with instant feedback
- **Native emitters** — Swift (iOS), Kotlin (Android), C# desktop
- **AppIr app model** — one architecture-neutral source of truth (`*.appir.json`) for state, actions, views and MVVM view models; lifted losslessly from TalkDSL or MAUI, edited as JSON (with a JSON Schema) or as TalkDSL, and emitted through the native emitters
- **Xamarin.Forms → MAUI migration** — `migrate-xamarin` plus a Migration Dashboard (manifest, diffs, gaps, build & deploy, AppIr)
- **MAUI migration** — import CommunityToolkit / MAUI samples into TalkDSL MVU apps, including pages whose views are written in **XAML or C#** (object initializers and `CommunityToolkit.Maui.Markup` chains) and **Blazor / `BlazorWebView`** Razor components compiled to offline WebAssembly (`Assets/blazor/`) and hosted natively inside `WebView` on Android, iOS, and Live desktop. Native **binding libraries** are recorded as `NuGet:` gaps and re-exposed through `Platforms/` plus `talkdsl.interop.json` ([docs](https://vlastik01.github.io/TalkDSL/user_guide.html#binding-libraries))

```smalltalk
CounterApp >> update: msg model: model [
    ^ msg match: #{
        #increment -> [ model at: #count putImmutable: ((model at: #count) + 1) ].
        #_ -> [ model ]
    }
]

CounterApp >> view: model dispatch: dispatch [
    ^ VerticalStack new
        spacing: 12;
        add: (Label new text: (model at: #count) asString; yourself);
        add: (Button new text: '+'; onTap: [ dispatch value: #increment ]; yourself);
        yourself
]
```

## Download

macOS on Apple Silicon. Requires [.NET 11](https://dotnet.microsoft.com/download).

Get both archives from the [latest release](https://github.com/vlastik01/TalkDSL/releases/latest).

**TalkDSL Studio**

```bash
tar -xzf TalkDSL-Studio.tar.gz
./TalkDSL-Studio/TalkDSL.Studio
# optional: ./TalkDSL-Studio/TalkDSL.Studio /path/to/SampleApp
```

**Migration Dashboard**

```bash
tar -xzf Migration-Dashboard.tar.gz
./Migration-Dashboard/MigrationDashboard
# optional: ./Migration-Dashboard/MigrationDashboard /path/to/XamarinApp ./out
```

## Documentation

Static site sources live in [`docs/`](docs/) (landing page: [`docs/index.html`](docs/index.html)).

| Doc | Description |
|-----|-------------|
| [Landing page](docs/index.html) | Two products, one engine: TalkDSL Studio and Migration Dashboard |
| [TalkDSL Studio](docs/talkdsl.html) | Live MVU language, widgets, and native emission |
| [Migration Dashboard](docs/migration.html) | Xamarin.Forms → ordinary .NET MAUI |
| [User guide](docs/user_guide.html) | Language, widgets, Live workflow, migrations, CLI, [AppIr](docs/user_guide.html#appir) |
| [Author a mobile app](docs/authoring-a-mobile-app.html) | End-to-end tutorial: the Errands app, Live, iOS, and Android |
| [Editing views with Figma MCP](docs/figma-mcp-views.html) | Pull Figma frames/tokens into `view:dispatch:`, push TalkDSL views to Figma, and widget mapping |
| [Architecture](docs/architecture.html) | Interpreter, emitters, MVU runtime, `AppIr` (app model + primitive contracts), and `TDSL001`–`TDSL004` analyzers |
| [Primitives](docs/primitives.html) | `<primitive: #…>` tags, canonical `AppIr` contracts, purity rules, and Live/Kotlin/Swift/C# lowering |
| [Smalltalk on C#](docs/smalltalk_on_csharp.html) | How the hosted Smalltalk model maps onto .NET and Native AOT guardrails |
| [Roslyn & guardrail analyzers](docs/roslyn_source_generator.html) | Static reflection-free codegen and `TDSL001`–`TDSL004` Roslyn analyzers |

To publish as **GitHub Pages** at `https://vlastik01.github.io/TalkDSL/`, the repository must be **public** (or on a plan that includes Pages for private repos). Then enable **Settings → Pages → Deploy from branch** with branch `main` (or `develop`) and folder `/docs`.

## Repository layout

| Path | Role |
|------|------|
| `src/St2Native.Core` | Parser, interpreter, `AppIr` app model and primitive contracts, emitters, MAUI and Xamarin migrators |
| `src/St2Native.Core/AppIrBridge` | TalkDSL ↔ AppIr lifter and printer, MAUI → AppIr, AppIr → MAUI, primitive linker |
| `src/TalkDSL.Analyzers` | Roslyn `IOperation` guardrail analyzers (`TDSL001`–`TDSL004`) |
| `src/St2Native.Cli` | CLI (`migrate-maui`, `migrate-xamarin`, `appir-*`, `host-parity`, emit, project tools) |
| `src/TalkDSL.Studio` | TalkDSL Studio: Live Avalonia host / browser |
| `src/TalkDSL.Shared.Desktop` | Device discovery and deploy targets shared by both desktop apps |
| `src/MigrationDashboard` | Migration Dashboard: Xamarin → MAUI, gaps, build & deploy; AppIr is optional |
| `docs/` | HTML documentation and GitHub Pages site |
| `MauiSamples/` | Sample MAUI → TalkDSL migrations (incl. `SampleMAUI/` Community Toolkit golden sample) |
| `SampleApp/` | Example TalkDSL apps |
| `tutorials/Errands/` | Errands app from the [mobile tutorial](docs/authoring-a-mobile-app.html) |

## Quick start

Build from source:

```bash
# Clone
git clone https://github.com/vlastik01/TalkDSL.git
cd TalkDSL

# Build
dotnet build TalkDSL.sln

# TalkDSL Studio (Live preview)
dotnet run --project src/TalkDSL.Studio

# Migrate a MAUI sample into TalkDSL (publishes BlazorWebView Razor apps as offline WASM when present)
dotnet run --project src/St2Native.Cli -- migrate-maui /path/to/MauiApp ./Out-TalkDSL

# Migration Dashboard: Xamarin.Forms → .NET MAUI
dotnet run --project src/St2Native.Cli -- migrate-xamarin /path/to/XamarinApp ./out --layout single
dotnet run --project src/MigrationDashboard

# Package both desktop products
./scripts/publish-products.sh

# AppIr: MAUI or TalkDSL → AppIr document → validate → native code
dotnet run --project src/St2Native.Cli -- appir-from-maui /path/to/MauiApp ./Out-TalkDSL
dotnet run --project src/St2Native.Cli -- appir-from-st tutorials/Errands
dotnet run --project src/St2Native.Cli -- appir-validate tutorials/Errands/Errands.appir.json
dotnet run --project src/St2Native.Cli -- appir-to-maui tutorials/Errands/Errands.appir.json ./errands-maui
dotnet run --project src/St2Native.Cli -- appir-emit tutorials/Errands/Errands.appir.json ./errands-native --arch viewmodel

# Refresh only the Blazor WebAssembly bundle (Assets/blazor/) for an existing TalkDSL workspace
dotnet run --project src/St2Native.Cli -- publish-blazor-wasm /path/to/MauiApp ./Out-TalkDSL

# Debug emit (source maps, message symbols). --existing is the same, and is the default.
dotnet run --project src/St2Native.Cli -- --debug SampleApp

# Release emit (no source maps; literal MVU messages become Msg objects)
dotnet run --project src/St2Native.Cli -- --release SampleApp

# Standalone Android / Swift handoff as ViewModel + StateFlow (or --arch udf | mvu)
dotnet run --project src/St2Native.Cli -- --arch viewmodel SampleApp

# Live vs Swift/Kotlin host gaps (writes HostParityGaps.md, exit 2 while any gap is open)
dotnet run --project src/St2Native.Cli -- host-parity
```

## Two gap reports

| Report | Command | What it lists |
|--------|---------|----------------|
| `MigrationGaps/` | `migrate-maui` | MAUI that did not become Smalltalk |
| `MigrationGaps/` | `migrate-xamarin` | Xamarin.Forms code that needs a person to finish the MAUI port |
| `HostParityGaps.md` | `host-parity` | Live behavior the SwiftUI or Compose emitter does not implement yet |

Smalltalk says what the screen does. Live, Swift, and Kotlin each do it themselves. A working Live window does not mean the phone build does the same thing. `host-parity` is the list of those differences. Checks are markers in `HostParityReport.Checks`. A row closes when the missing emitter contains its marker and you run the command again.

## Links

- **Site:** [vlastik01.github.io/TalkDSL](https://vlastik01.github.io/TalkDSL/)
- **GitHub:** [vlastik01/TalkDSL](https://github.com/vlastik01/TalkDSL)
- **Release downloads:** [latest release](https://github.com/vlastik01/TalkDSL/releases/latest)
- **Docs (in repo):** [docs/index.html](docs/index.html) — [TalkDSL Studio](docs/talkdsl.html) · [Migration Dashboard](docs/migration.html)
- **Issue tracker:** [github.com/vlastik01/TalkDSL/issues](https://github.com/vlastik01/TalkDSL/issues)

## Licensing & Generated Code

* **Core Compiler, Specs & Docs:** Licensed under the [Apache License, Version 2.0](LICENSE).
* **Ownership of Generated Code:** All source code emitted by TalkDSL from your DSL definitions belongs strictly to you. Output generated by the transpiler is not a derivative work of TalkDSL and carries no licensing obligations under this repository.
* **Commercial Modules:** Optional enterprise emitters, runtime modules, or commercial integrations (if distributed separately) are governed by their respective commercial license terms.

## Contributing

Contributions are welcome! All pull requests require a Developer Certificate of Origin (DCO) sign-off (`git commit -s`). See [CONTRIBUTING.md](CONTRIBUTING.md) for details.

## Sponsors

Thank you to everyone supporting TalkDSL Studio and the Migration Dashboard.

Monthly sponsors at $25 and above are listed here. Sponsors at $100 and above are also listed on the [project site](https://vlastik01.github.io/TalkDSL/).

[![Sponsor](https://img.shields.io/badge/Sponsor-f6f8fa?logo=githubsponsors&logoColor=EA4AAA)](https://github.com/sponsors/vlastik01)


No monthly sponsors yet.

## Donate

TalkDSL is open-source software licensed under Apache-2.0. Support ongoing development with GitHub Sponsors, or with crypto as an alternative:

* **GitHub Sponsors:** [github.com/sponsors/vlastik01](https://github.com/sponsors/vlastik01)
* **Donate page:** [vlastik01.github.io/TalkDSL/donate.html](https://vlastik01.github.io/TalkDSL/donate.html) (GitHub Sponsors, plus QR, copy address, and browser wallet)
* **EVM Address:** `0xDE2a7614c263cF2ad5e1dB3cE164d11172f3BF5c`
* **Accepted Assets:** Any native coin or ERC-20 token (`ETH`, `USDC`, `USDT`, `DAI`, etc.)
* **Supported Networks:** Any EVM-compatible network (Ethereum Mainnet, Base, Arbitrum One, Optimism, Polygon, BNB Chain, Avalanche C-Chain, etc.)

> **Important:** Send only from EVM-compatible networks. Do not send Bitcoin (`BTC`), Solana (`SOL`), TON, or other non-EVM assets to this `0x` address.

