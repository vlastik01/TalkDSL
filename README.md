# TalkDSL

**TalkDSL** is a Smalltalk-shaped MVU language for building native apps once and running them everywhere — Live desktop preview, iOS, Android, and desktop — through a shared interpreter and native emitters.

Write declarative UI and deterministic `update:model:` logic in `.st` sources. The same app can be explored in the Live host, migrated from .NET MAUI, and emitted to Swift, Kotlin, or C#.

> Formerly developed as *SmallSharp* / *st2native*. The language and toolchain are TalkDSL; some package and solution names still say SmallSharp while the rename lands.

## What you get

- **MVU core** — `init`, `update:model:`, `view:dispatch:`, plus `Cmd` / `Sub` for effects
- **Live host** — Avalonia desktop preview with instant feedback
- **Native emitters** — Swift (iOS), Kotlin (Android), C# desktop
- **MAUI migration** — import CommunityToolkit / MAUI samples into TalkDSL MVU apps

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

## Documentation

Static site sources live in [`docs/`](docs/) (landing page: [`docs/index.html`](docs/index.html)).

| Doc | Description |
|-----|-------------|
| [Landing page](docs/index.html) | TalkDSL overview and quick links |
| [User guide](docs/user_guide.html) | Language, widgets, Live workflow |
| [Architecture](docs/architecture.html) | Interpreter, emitters, MVU runtime |
| [Smalltalk on C#](docs/smalltalk_on_csharp.html) | How the hosted Smalltalk model maps onto .NET |
| [Roslyn source generator](docs/roslyn_source_generator.html) | Codegen / generator notes |

To publish as **GitHub Pages** at `https://vlastik01.github.io/TalkDSL/`, the repository must be **public** (or on a plan that includes Pages for private repos). Then enable **Settings → Pages → Deploy from branch** with branch `main` (or `develop`) and folder `/docs`.

## Repository layout

| Path | Role |
|------|------|
| `src/St2Native.Core` | Parser, interpreter, emitters, MAUI migrator |
| `src/St2Native.Cli` | CLI (`migrate-maui`, emit, project tools) |
| `src/SmalltalkBrowser` | Live Avalonia host / browser |
| `docs/` | HTML documentation and GitHub Pages site |
| `MauiSamples/` | Sample MAUI → TalkDSL migrations (incl. `SampleMAUI/` Community Toolkit golden sample) |
| `SampleApp/` | Example TalkDSL apps |

## Quick start

```bash
# Clone
git clone https://github.com/vlastik01/TalkDSL.git
cd TalkDSL

# Build
dotnet build SmallSharp.sln

# Live preview (Smalltalk Browser)
dotnet run --project src/SmalltalkBrowser

# Migrate a MAUI sample into TalkDSL
dotnet run --project src/St2Native.Cli -- migrate-maui /path/to/MauiApp ./Out-TalkDSL
```

## Links

- **GitHub:** [vlastik01/TalkDSL](https://github.com/vlastik01/TalkDSL)
- **Docs (in repo):** [docs/index.html](docs/index.html)
- **Issue tracker:** [github.com/vlastik01/TalkDSL/issues](https://github.com/vlastik01/TalkDSL/issues)

## License

See repository license information when present; otherwise all rights reserved by the project authors.
