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
    Release
}
