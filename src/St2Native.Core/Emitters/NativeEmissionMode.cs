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
    /// </summary>
    PureNative
}
