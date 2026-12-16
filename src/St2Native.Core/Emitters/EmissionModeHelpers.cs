using System.Text.RegularExpressions;

namespace St2Native.Core.Emitters;

internal static class EmissionModeHelpers
{
    private static readonly Regex CaretReturnRegex = new(
        @"(^|[\s.;])\^(?!\s*=)",
        RegexOptions.Compiled);

    public static bool IsPureNative(NativeEmissionMode mode)
        => mode is NativeEmissionMode.PureNative or NativeEmissionMode.Release
            or NativeEmissionMode.Standalone;

    public static bool IsStandalone(NativeEmissionMode mode)
        => mode == NativeEmissionMode.Standalone;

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

    public static bool BodyHasExplicitCaretReturn(string? bodySource)
    {
        if (string.IsNullOrWhiteSpace(bodySource))
            return false;
        return CaretReturnRegex.IsMatch(StripCommentsAndPragmas(bodySource));
    }

    public static List<string> StripTrailingPlaceholderReturn(IReadOnlyList<string> lines, string placeholder)
    {
        var result = lines.ToList();
        while (result.Count > 0)
        {
            var last = result[^1].Trim();
            if (last.Length == 0)
            {
                result.RemoveAt(result.Count - 1);
                continue;
            }

            if (string.Equals(last, placeholder, StringComparison.Ordinal))
            {
                // Keep the placeholder when it is the method's only real statement
                // and Existing mode needs a typed return — PureNative callers omit empty bodies instead.
                var hasOther = result.Take(result.Count - 1).Any(l => l.Trim().Length > 0);
                if (hasOther)
                    result.RemoveAt(result.Count - 1);
            }
            break;
        }
        return result;
    }

    public static string StripCommentsAndPragmas(string body)
    {
        var noBlock = Regex.Replace(body, "\"[^\"]*\"", " ");
        noBlock = Regex.Replace(noBlock, "<[^>]+>", " ");
        return noBlock.Trim();
    }
}
