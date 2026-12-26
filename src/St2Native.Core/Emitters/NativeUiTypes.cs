namespace St2Native.Core.Emitters;

/// <summary>
/// Host-neutral type names from <see cref="NativeComposeProgram"/> rendered for SwiftUI.
/// Kotlin keeps <c>Boolean</c> / <c>List&lt;T&gt;</c>; Swift uses <c>Bool</c> / <c>[T]</c>.
/// </summary>
internal static class NativeUiTypes
{
    public static string SwiftType(string hostType)
    {
        if (string.IsNullOrEmpty(hostType)) return "String";
        if (hostType is "Boolean") return "Bool";
        if (hostType is "Any?" or "Any") return "Any";
        if (hostType is "Unit") return "Void";
        if (hostType.StartsWith("List<", StringComparison.Ordinal) && hostType.EndsWith('>'))
            return "[" + SwiftType(hostType[5..^1]) + "]";
        if (hostType.StartsWith("(Msg) ->", StringComparison.Ordinal))
            return "(Msg) -> Void";
        if (hostType.Contains("Composable", StringComparison.Ordinal))
            return "AnyView";
        return hostType;
    }

    public static string DefaultSwift(string hostType)
    {
        if (hostType is "Boolean") return "false";
        if (hostType is "Int") return "0";
        if (hostType is "Double") return "0.0";
        if (hostType is "String") return "\"\"";
        if (hostType is "Any?" or "Any") return "\"\"";
        if (hostType.StartsWith("List<", StringComparison.Ordinal))
            return "[]";
        return hostType + "()";
    }

    public static string SwiftMsgCase(string messageName)
        => StandaloneMvuAnalyzer.Pascal(messageName);
}
