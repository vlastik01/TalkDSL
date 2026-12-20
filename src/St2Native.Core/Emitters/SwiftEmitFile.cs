namespace St2Native.Core.Emitters;

/// <summary>
/// One Swift source file produced by Standalone multi-file emit.
/// <see cref="RelativePath"/> is relative to the Swift package root (e.g. <c>model/CounterAppModel.swift</c>).
/// </summary>
public readonly record struct SwiftEmitFile(string RelativePath, string Contents);
