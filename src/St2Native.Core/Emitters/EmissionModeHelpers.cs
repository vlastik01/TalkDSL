using System.Text.RegularExpressions;

namespace St2Native.Core.Emitters;

internal static class EmissionModeHelpers
{
    public static bool IsPureNative(NativeEmissionMode mode)
        => mode is NativeEmissionMode.PureNative or NativeEmissionMode.Release
            or NativeEmissionMode.Standalone;

    public static bool IsStandalone(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Standalone;

    public static bool IsNativeUi(NativeEmissionMode mode)
        => mode is NativeEmissionMode.NativeUi or NativeEmissionMode.NativeCompose;

    public static bool IsNativeCompose(NativeEmissionMode mode)
        => IsNativeUi(mode);

    public static bool ShouldEmitReleaseMessages(NativeEmissionMode mode)
        => mode is NativeEmissionMode.Release or NativeEmissionMode.Standalone;

    public static bool ShouldEmitTypedMvu(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Standalone;

    public static bool ShouldEmitComposeViews(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Standalone;

    public static bool ShouldEmitSourceMaps(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Existing;

    public static bool ShouldEmitTraceComments(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Existing;

    public static bool ShouldEmitInspectorHooks(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Existing;

    /// <summary>
    /// Smalltalk methods without an explicit <c>^</c> still yield the last expression.
    /// Empty bodies (or comment-only bodies) are the placeholder-return case PureNative omits.
    /// </summary>
    public static bool BodyIsEffectivelyEmpty(string? bodySource)
    {
        if (string.IsNullOrWhiteSpace(bodySource))
            return true;
        var cleaned = StripCommentsAndPragmas(bodySource);
        return string.IsNullOrWhiteSpace(cleaned);
    }

    public static string StripCommentsAndPragmas(string body)
    {
        var noBlock = Regex.Replace(body, "\"[^\"]*\"", " ");
        noBlock = Regex.Replace(noBlock, "<[^>]+>", " ");
        return noBlock.Trim();
    }
}
