# Migration gap — GridMixedTracks

- **Category:** `Layout`
- **Source:** `Grid` with nested `RowDefinitions` / `ColumnDefinitions` (`Auto`, `*`, fixed) plus `Grid.RowSpan` / `Grid.ColumnSpan`
- **Message:** ControlGallery Grid demo was flattened to packed stacks; star cells and spans collapsed to content-sized labels.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"MAUI Auto,*,100 + RowSpan/ColumnSpan → first-class Grid."
^ Grid new
    columns: 3;
    rows: 3;
    columnWidths: 'auto,*,100';
    rowHeights: 'auto,*,100';
    spacing: 8;
    add: (Label new text: 'Autosized cell'; row: 0; column: 0; yourself);
    add: (Label new text: 'Leftover space'; row: 1; column: 1; yourself);
    add: (Label new text: 'Span two rows'; row: 0; column: 2; rowSpan: 2; yourself);
    add: (Label new text: 'Span 2 columns'; row: 2; column: 0; columnSpan: 2; yourself);
    add: (Label new text: 'Fixed 100x100'; row: 2; column: 2; yourself);
    yourself
```

## Host / emitter notes

`MauiXamlParser` flattens nested `RowDefinition` / `ColumnDefinition` into `RowDefinitions` / `ColumnDefinitions` attributes and reads `Grid.RowSpan` / `Grid.ColumnSpan`. `TalkDSLMvuEmitter.ShouldEmitFirstClassGrid` emits a real `Grid` when any child spans cells or any track is a fixed pixel size; `Auto,*,Auto` list rows without spans still use `EmitGridAsStacks` / `DockPanel`. Live `BuildStarGrid`, desktop emitter, Android `TalkDSLGrid` (`SubcomposeLayout` with `auto`/`*`/fixed tracks, spans, and `LocalTalkDSLGridCell` full-cell `Label`/`Card` sizing; nested children render through `RenderGridCellDescendant` so a title Label does not `fillMaxSize` over the description), and iOS `SsGridView` honor `rowHeights:` alongside `columnWidths:`. A Grid with `rowHeights: '*'` inside a vertical `ScrollView` wraps to its row content (`GridStarRowInScroll`): Live Avalonia already does this; Android must not give that Grid `weight`/`fillMaxHeight` under unbounded scroll height; iOS must not let `GeometryReader` collapse the row to 0. A row-spanning child still sizes Auto columns (`GridSpanAutoColumn`): Live `GridSpanSlot` reports the child's width and zero height, so an icon tile or date on a 2-row list row does not collapse the Auto column. Colored `BoxView` fills become `Card` with `backgroundColor:`. Locked by `Grid2DTracksAndSpans` and `GridSpanAutoColumn` in `HostParityReport.Checks` (`HostParityReportTests`).
