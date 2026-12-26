namespace St2Native.Core.Emitters;

public enum NativeEmissionMode
{
    /// <summary>
    /// Preserves #sourceLocation / #line directives, // Source: comments,
    /// Smalltalk headers/comments, and runtime/inspector/interop hooks.
    /// </summary>
    Existing,

    /// <summary>
    /// Emits clean, human-editable native source code with zero Smalltalk traces,
    /// source-line directives, Smalltalk comments, or placeholder return stubs.
    /// Message symbols stay <c>TalkDSLSymbol</c>.
    /// </summary>
    PureNative,

    /// <summary>
    /// Release emit. Same stripping as <see cref="PureNative"/>, and literal MVU
    /// message symbols are <c>Msg</c> objects. Debug (<see cref="Existing"/>) keeps
    /// symbols and source maps. A <c>&lt;primitive&gt;</c> helper has no Smalltalk
    /// body, so a source map never steps into it.
    /// </summary>
    Release,

    /// <summary>
    /// Native-shaped emit for <b>any</b> TalkDSL project (Kotlin + Swift). Typed <c>Model</c>,
    /// payload-aware <c>Msg</c>, brand-scrubbed runtime (no <c>TalkDSL*</c>), multi-file package,
    /// and Compose / SwiftUI when the widget cascade is simple. Architectures:
    /// <see cref="StandaloneArchitecture"/> (MVU / ViewModel / UDF). Same stripping as
    /// <see cref="PureNative"/> / <see cref="Release"/>. <c>.st</c> remains source of truth;
    /// re-emit overwrites <c>Generated/</c>. Select via <c>--standalone</c> / <c>--arch</c>.
    /// </summary>
    Standalone,

    /// <summary>
    /// Maintainable Jetpack Compose program: typed state, sealed actions, and
    /// <c>@Composable</c> screens. Architectures:
    /// <see cref="StandaloneArchitecture"/> (MVU / ViewModel / UDF).
    /// Additive — Existing, Pure Native, Release, and Standalone stay unchanged.
    /// Select via <c>--native-compose --arch mvu|viewmodel|udf</c>.
    /// <c>--arch</c> alone still means Standalone.
    /// </summary>
    NativeCompose
}
