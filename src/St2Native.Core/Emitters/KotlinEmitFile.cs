namespace St2Native.Core.Emitters;

/// <summary>
/// One Kotlin source file produced by Standalone multi-file emit.
/// <see cref="RelativePath"/> is relative to the package root (e.g. <c>model/TeaserAppModel.kt</c>).
/// </summary>
public readonly record struct KotlinEmitFile(string RelativePath, string Contents);
