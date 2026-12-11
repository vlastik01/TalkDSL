# Host parity gaps

Smalltalk says what the screen does. Each host does it on its own.
Live can implement a behavior while the SwiftUI and Compose emitters still skip it.
A device build then does not match the Live window.

`MigrationGaps/` is written only by `migrate-maui`. It lists MAUI that did not become Smalltalk.
This file is written by `st2native host-parity`. It lists Live behaviors the native emitters still lack.

Checks live in `HostParityReport.Checks`. Each check looks for a source marker:
`MainWindow.axaml.cs` (Live), `SwiftEmitter.cs` (iOS), `KotlinAndroidEmitter.cs` (Android).
A row closes when the missing emitter contains its marker. Run the command again to refresh this file.

```bash
dotnet run --project src/St2Native.Cli -- host-parity
```

Exit code 2 means at least one gap is open. Exit code 0 means every listed behavior is in all three hosts.

Gaps: 1

## FlyoutSlide

- **Live:** present
- **Swift:** missing
- **Kotlin:** missing
- **What to fix:** Live slides the menu in over 320ms and fades the shade (SlideFlyout). The iPhone host inserts the pane with `if isOpen`, so it pops. The Android host uses the Material drawer's default open(). Both emitters need the same overlay slide and shade fade, without rebuilding the page mid-slide.

