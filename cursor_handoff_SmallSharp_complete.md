# SmallSharp Handoff Document for Cursor (`SmallSharp-complete`)

## 1. Objective & Baseline Target
- **Target Project Baseline:** `SmallSharp-complete` (the 40-file unified SmallSharp codebase) [cite: 2].
- **Local Workspace Directory:** `/Users/vlastik01/FabulousProjects/SmallSharp-fixed-v8` (or a newly extracted `SmallSharp-complete` folder if you already downloaded `SmallSharp-complete.zip` from the earlier session).
- **Goal:** Ensure the local workspace matches the full 40-file `SmallSharp-complete` architecture, builds cleanly (`dotnet build SmallSharp.sln`), launches `SmalltalkBrowser`, and follows the Git workflow of committing on `develop` and promoting `develop` to `main`. Do not create feature branches.

---

## 2. `SmallSharp-complete` Architecture & File Manifest (40 Files)

Verify or scaffold the workspace so it includes all modules from `SmallSharp-complete` [cite: 2]:

```text
SmallSharp-complete/
├── SmallSharp.sln
├── docs/
│   ├── architecture.html
│   └── user-guide.html
├── src/
│   ├── St2Native.Core/
│   │   ├── St2Native.Core.csproj
│   │   ├── Ast/SmalltalkNodes.cs
│   │   ├── Parsing/
│   │   │   ├── PharoImporter.cs          # Pharo Tonel (.class.st) & Chunk (.st/.cs) file-in + deduplication
│   │   │   └── SmalltalkParser.cs        # .st parser + platform detection (.ios.st, .android.st, .macos.st, .win.st, .desktop.st, .cs.st)
│   │   ├── Project/
│   │   │   ├── ProjectSpec.cs            # SmallSharpProject declarative specification model
│   │   │   └── ProjectExtractor.cs       # Reachability tree-shaking, protocol pruning, asset/library scoping
│   │   ├── Emitters/
│   │   │   ├── SelectorMapper.cs         # Loads smallsharp.interop.json selector & library rules
│   │   │   ├── SwiftEmitter.cs           # Swift / SwiftUI + Package.swift generator (#sourceLocation)
│   │   │   ├── KotlinEmitter.cs          # Kotlin / Jetpack Compose + build.gradle.kts generator
│   │   │   ├── CSharpEmitter.cs          # C# NativeAOT (.g.cs) generator (#line directives)
│   │   │   └── CSharpDesktopEmitter.cs   # Non-AOT C# Desktop (CLR/JIT + Avalonia) generator (<PublishAot>false</PublishAot>)
│   │   ├── Interpreter/
│   │   │   └── SmalltalkInterpreter.cs   # In-memory AST tree-walker (Unary -> Binary -> Keyword, blocks, cascades, match:, UI DSL)
│   │   └── Workspace/
│   │       └── SmalltalkWorkspace.cs     # Loads .st files, discovers SmallSharpProject subclasses, surgical SaveMethodSource, RebuildAllTargets
│   ├── St2Native.Cli/
│   │   ├── St2Native.Cli.csproj
│   │   └── Program.cs                    # CLI commands: extract / build, filein, eval, check-deps
│   └── SmalltalkBrowser/
│       ├── SmalltalkBrowser.csproj
│       ├── Program.cs
│       ├── App.axaml / App.axaml.cs
│       ├── MainWindow.axaml / MainWindow.axaml.cs
│       └── ViewModels/SystemBrowserViewModel.cs
├── interop/
│   ├── CSharpNativeAotLib/
│   │   ├── SmallSharp.NativeAotLib.csproj
│   │   ├── PricingEngineExports.cs
│   │   └── include/ (smallsharp_aot.h, module.modulemap)
│   ├── SwiftCryptoKitWrapper/
│   │   ├── Package.swift
│   │   └── Sources/SwiftCryptoKitWrapper/BiometricVault.swift
│   └── KotlinSyncEngine/
│       ├── build.gradle.kts
│       └── src/commonMain/kotlin/com/smallsharp/sync/OfflineSyncEngine.kt
├── PharoSamples/
│   ├── PharoTonelAccount.class.st
│   └── PharoChunkGeometry.st
└── SampleApp/
    ├── smallsharp.interop.json
    ├── Projects/Projects.st              # CounterMobileProject, CheckoutSuiteProject
    ├── Shared/App.st                     # CounterApp, TodoApp, CheckoutService, DevScratchpadHelper
    └── Platforms/
        ├── iOS/App.ios.st
        └── Android/App.android.st
```

---

## 3. Immediate Setup & Verification Steps for Cursor

### Step 1: Resolve macOS `getcwd()` / SDK Environment Issues
- If `dotnet run` throws `getcwd() failed: Operation not permitted`, ensure the terminal/IDE working directory points to an existing, permitted folder (`cd /Users/vlastik01/FabulousProjects/SmallSharp-fixed-v8` or the extracted `SmallSharp-complete` directory) and verify macOS Privacy & Security -> Files and Folders permissions for Cursor.
- Check installed .NET SDKs (`dotnet --list-sdks`). Ensure `<TargetFramework>` across `St2Native.Core.csproj`, `St2Native.Cli.csproj`, and `SmalltalkBrowser.csproj` matches an installed SDK (`net8.0` or `net11.0`).

### Step 2: Verify `SmallSharp-complete` Completeness & Build
1. Confirm all 40 files from the manifest above exist (especially `PharoImporter.cs`, `PharoSamples/`, `interop/` libraries, and `docs/`).
2. Check `SmallSharp.sln` so each `ProjectConfigurationPlatforms` line (`ActiveCfg` and `Build.0`) is on its own line (preventing `MSB5007`).
3. Ensure `SmalltalkInterpreter.cs` evaluates leading unary messages (e.g., `new` in `HorizontalStack new spacing: 12`) before keyword arguments, and splits top-level `;` cascades while preserving `yourself` and building nested `StWidgetNode` children.
4. Build and run:
   ```bash
   dotnet clean SmallSharp.sln
   dotnet build SmallSharp.sln
   dotnet run --project src/SmalltalkBrowser -- SampleApp
   ```

### Step 3: Smoke-Test Core Workflows
- **4-Pane System Browser & Live Desktop Runner:** Select `CounterApp` or `TodoApp` and click **`▶ Run Desktop App`** to verify live MVU rendering (`init`, `update:model:`, `view:dispatch:`) and button interactions.
- **Workspace Playground (`Print It`):** Select `PricingEngine calculateTotalFor: 100 taxRate: 0.08` and press `Cmd+P` / `Ctrl+P` to verify inline evaluation (`=> 108`).
- **Project Extraction & Tree-Shaking:** Switch the **Active Project** dropdown between `CounterMobileApp` and `CheckoutSuite`, inspect the **Project Extraction Manifest** tab (verifying `dev-playground` protocols and `DevScratchpadHelper` are pruned), and test CLI generation:
  ```bash
  dotnet run --project src/St2Native.Cli -- SampleApp CounterMobileApp
  dotnet run --project src/St2Native.Cli -- SampleApp CheckoutSuite
  ```

---

## 4. Cursor Rules & DevOps Workflow (`develop` -> `main`)

Create `.cursor/rules/smallsharp-dsl.mdc` in the repository root with these conventions [cite: 2]:
1. **Unambiguous MVU Boundaries:** Keep state transitions deterministic in `update:model:` and keep `view:dispatch:` focused on declarative layout/widget trees [cite: 2].
2. **Pattern Matching & Immutable Updates:** Include a `#_` wildcard fallback branch in `match:` expressions, and use immutable updates (`at:putImmutable:`, `addImmutable:`, `removeAtImmutable:`) [cite: 2].
3. **Cascades & Return Values:** End widget cascades (`;`) with `; yourself` when returning the constructed receiver object [cite: 2].
4. **Interpreter & Emitter Parity:** Keep selectors, blocks (`[ ... ]`), and platform extension files (`.ios.st`, `.android.st`, `.macos.st`, `.win.st`) compatible with both `SmalltalkInterpreter` and all four emitters (`SwiftEmitter`, `KotlinEmitter`, `CSharpEmitter`, `CSharpDesktopEmitter`) [cite: 2].
5. **Git PR Pipeline (no feature branches for now):**
   - Do feature, UI/MVU, parser, runtime, emitter, and migration work directly on `develop`. Do not create `feat/*` branches, and do not commit directly to `main` [cite: 2].
   - Promote a reviewed, verified `develop` batch with a pull request into `main` [cite: 2].
