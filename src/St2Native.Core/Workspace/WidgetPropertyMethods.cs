using St2Native.Core.Ast;

namespace St2Native.Core.Workspace;

/// <summary>
/// Widget property methods declared in app sources, e.g. a method whose body carries
/// <c>&lt;primitive: #widgetProp&gt;</c> or <c>&lt;primitive: #widgetFlag&gt;</c>. The built-in catalog
/// covers its own properties; this registry lets a method on the user's own class (or an extension
/// of a built-in widget class) be emitted as a property on every host, like a catalog property.
/// Emitters register the method list they are about to emit; the workspace registers on reload.
/// </summary>
public static class WidgetPropertyMethods
{
    // Per thread: an emit registers its methods and transpiles them on the same thread, so
    // parallel emits (tests, previews) never see each other's selectors.
    [ThreadStatic] private static HashSet<string>? _props;
    [ThreadStatic] private static HashSet<string>? _flags;

    public const string PropPrimitive = "<primitive: #widgetProp>";
    public const string FlagPrimitive = "<primitive: #widgetFlag>";

    /// <summary>Replace the registered selectors with those declared by <paramref name="methods"/>.</summary>
    public static void Register(IEnumerable<MethodNode> methods)
    {
        var props = new HashSet<string>(StringComparer.Ordinal);
        var flags = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in methods)
        {
            if (method.IsClassSide)
                continue;
            var body = method.BodySource ?? string.Empty;
            if (body.Contains(PropPrimitive, StringComparison.Ordinal) && method.Selector.EndsWith(':'))
                props.Add(method.Selector);
            else if (body.Contains(FlagPrimitive, StringComparison.Ordinal) && !method.Selector.Contains(':'))
                flags.Add(method.Selector);
        }

        _props = props;
        _flags = flags;
    }

    public static bool IsProp(string selector) => _props?.Contains(selector) ?? false;

    public static bool IsFlag(string selector) => _flags?.Contains(selector) ?? false;

    /// <summary>Source of the generated property setter, in the form the built-in catalog uses.</summary>
    public static string PropMethodSource(string className, string selector, string protocol = "properties")
    {
        var name = selector.TrimEnd(':');
        return $"{className} >> {selector} aValue [\n" +
               $"    <protocol: '{protocol}'>\n" +
               $"    \"Set the {name} property and return the receiver.\"\n" +
               $"    {PropPrimitive}\n" +
               "    ^ self\n" +
               "]";
    }
}
