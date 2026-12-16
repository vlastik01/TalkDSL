namespace St2Native.Core.AppIr;

public enum AppIrTypeKind
{
    Unit,
    Bool,
    Int64,
    Float64,
    String,
    Bytes,
    Optional,
    List,
    Map,
    Record,
    Union,
    Result
}

/// <summary>
/// Closed, language-neutral IR schema type used in canonical primitive contracts.
/// Platform-specific types (Task&lt;T&gt;, HttpResponseMessage, ReadOnlySpan&lt;char&gt;,
/// URLSession, OkHttpClient, raw Exception/Throwable) are forbidden here.
/// </summary>
public abstract record AppIrType(AppIrTypeKind Kind)
{
    public abstract string CanonicalName { get; }
}

public sealed record AppIrUnitType() : AppIrType(AppIrTypeKind.Unit)
{
    public override string CanonicalName => "Unit";
}

public sealed record AppIrScalarType(AppIrTypeKind ScalarKind) : AppIrType(ScalarKind)
{
    public override string CanonicalName => ScalarKind switch
    {
        AppIrTypeKind.Bool => "Bool",
        AppIrTypeKind.Int64 => "Int64",
        AppIrTypeKind.Float64 => "Float64",
        AppIrTypeKind.String => "String",
        AppIrTypeKind.Bytes => "Bytes",
        _ => throw new ArgumentOutOfRangeException(nameof(ScalarKind), ScalarKind, "Not a scalar AppIr type.")
    };
}

public sealed record AppIrOptionalType(AppIrType Element) : AppIrType(AppIrTypeKind.Optional)
{
    public override string CanonicalName => $"Optional<{Element.CanonicalName}>";
}

public sealed record AppIrListType(AppIrType Element) : AppIrType(AppIrTypeKind.List)
{
    public override string CanonicalName => $"List<{Element.CanonicalName}>";
}

public sealed record AppIrMapType(AppIrType Value) : AppIrType(AppIrTypeKind.Map)
{
    public override string CanonicalName => $"Map<String, {Value.CanonicalName}>";
}

public sealed record AppIrRecordField(string Name, AppIrType Type);

public sealed record AppIrRecordType(string Name, IReadOnlyList<AppIrRecordField> Fields)
    : AppIrType(AppIrTypeKind.Record)
{
    public override string CanonicalName => Name;
}

public sealed record AppIrUnionCase(string Name, AppIrType? Payload = null);

public sealed record AppIrUnionType(string Name, IReadOnlyList<AppIrUnionCase> Cases)
    : AppIrType(AppIrTypeKind.Union)
{
    public override string CanonicalName => Name;
}

public sealed record AppIrResultType(AppIrType OkType, IReadOnlyList<AppIrErrorKind> ErrorKinds)
    : AppIrType(AppIrTypeKind.Result)
{
    public override string CanonicalName =>
        $"Result<{OkType.CanonicalName}, ErrorKind[{string.Join("|", ErrorKinds)}]>";
}

public static class AppIrTypes
{
    public static readonly AppIrType Unit = new AppIrUnitType();
    public static readonly AppIrType Bool = new AppIrScalarType(AppIrTypeKind.Bool);
    public static readonly AppIrType Int64 = new AppIrScalarType(AppIrTypeKind.Int64);
    public static readonly AppIrType Float64 = new AppIrScalarType(AppIrTypeKind.Float64);
    public static readonly AppIrType String = new AppIrScalarType(AppIrTypeKind.String);
    public static readonly AppIrType Bytes = new AppIrScalarType(AppIrTypeKind.Bytes);

    public static AppIrOptionalType Optional(AppIrType element) => new(element);
    public static AppIrListType List(AppIrType element) => new(element);
    public static AppIrMapType Map(AppIrType value) => new(value);
    public static AppIrRecordType Record(string name, params AppIrRecordField[] fields) => new(name, fields);
    public static AppIrUnionType Union(string name, params AppIrUnionCase[] cases) => new(name, cases);

    public static AppIrResultType Result(AppIrType okType, params AppIrErrorKind[] errors)
        => new(okType, errors.Length > 0 ? errors : new[] { AppIrErrorKind.None });

    public static IEnumerable<AppIrType> Walk(AppIrType root)
    {
        yield return root;
        switch (root)
        {
            case AppIrOptionalType opt:
                foreach (var child in Walk(opt.Element)) yield return child;
                break;
            case AppIrListType list:
                foreach (var child in Walk(list.Element)) yield return child;
                break;
            case AppIrMapType map:
                foreach (var child in Walk(map.Value)) yield return child;
                break;
            case AppIrRecordType rec:
                foreach (var f in rec.Fields)
                    foreach (var child in Walk(f.Type)) yield return child;
                break;
            case AppIrUnionType union:
                foreach (var c in union.Cases)
                    if (c.Payload is not null)
                        foreach (var child in Walk(c.Payload)) yield return child;
                break;
            case AppIrResultType res:
                foreach (var child in Walk(res.OkType)) yield return child;
                break;
        }
    }
}

/// <summary>
/// Audits raw type declarations and rejects/normalizes platform-specific types
/// (such as Task&lt;T&gt;, HttpResponseMessage, ReadOnlySpan&lt;char&gt;, raw Exception)
/// into canonical language-neutral AppIr schema types.
/// </summary>
public static class AppIrTypeNormalizer
{
    private static readonly string[] ForbiddenPlatformTokens =
    {
        "Task<", "Task", "ValueTask<", "ValueTask",
        "HttpResponseMessage", "HttpRequestMessage", "HttpClient",
        "ReadOnlySpan<", "Span<", "ReadOnlyMemory<", "Memory<",
        "Exception", "System.Exception", "Throwable", "NSError",
        "URLSession", "URLResponse", "OkHttpClient",
        "dynamic", "System.Object", "object", "Any", "Any?"
    };

    public static bool IsForbiddenPlatformType(string? rawTypeName)
    {
        if (string.IsNullOrWhiteSpace(rawTypeName))
            return true;

        var trimmed = rawTypeName.Trim();
        foreach (var token in ForbiddenPlatformTokens)
        {
            if (token.EndsWith('<'))
            {
                if (trimmed.StartsWith(token, StringComparison.Ordinal) ||
                    trimmed.Contains(token, StringComparison.Ordinal))
                    return true;
            }
            else if (string.Equals(trimmed, token, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryParseCanonical(string rawTypeName, out AppIrType? type, out string? error)
    {
        type = null;
        error = null;
        if (string.IsNullOrWhiteSpace(rawTypeName))
        {
            error = "AppIr type name cannot be empty.";
            return false;
        }

        var trimmed = rawTypeName.Trim();
        if (IsForbiddenPlatformType(trimmed))
        {
            error = $"Platform-specific type '{trimmed}' is forbidden in canonical AppIr contracts. Use canonical IR types (Bool, Int64, Float64, String, Bytes, Optional<T>, List<T>, Map<String, T>, Result<T, ErrorKind>).";
            return false;
        }

        switch (trimmed)
        {
            case "Unit": type = AppIrTypes.Unit; return true;
            case "Bool": type = AppIrTypes.Bool; return true;
            case "Int64": type = AppIrTypes.Int64; return true;
            case "Float64": type = AppIrTypes.Float64; return true;
            case "String": type = AppIrTypes.String; return true;
            case "Bytes": type = AppIrTypes.Bytes; return true;
        }

        if (trimmed.StartsWith("Optional<", StringComparison.Ordinal) && trimmed.EndsWith('>'))
        {
            var inner = trimmed[9..^1];
            if (!TryParseCanonical(inner, out var elem, out error) || elem is null)
                return false;
            type = AppIrTypes.Optional(elem);
            return true;
        }

        if (trimmed.StartsWith("List<", StringComparison.Ordinal) && trimmed.EndsWith('>'))
        {
            var inner = trimmed[5..^1];
            if (!TryParseCanonical(inner, out var elem, out error) || elem is null)
                return false;
            type = AppIrTypes.List(elem);
            return true;
        }

        if (trimmed.StartsWith("Map<", StringComparison.Ordinal) && trimmed.EndsWith('>'))
        {
            var inner = trimmed[4..^1];
            var comma = FindTopLevelComma(inner);
            if (comma < 0)
            {
                error = $"Map type '{trimmed}' must have form Map<String, T>.";
                return false;
            }
            var keyPart = inner[..comma].Trim();
            var valPart = inner[(comma + 1)..].Trim();
            if (!string.Equals(keyPart, "String", StringComparison.Ordinal))
            {
                error = $"Map key type '{keyPart}' must be String in canonical AppIr contracts.";
                return false;
            }
            if (!TryParseCanonical(valPart, out var valType, out error) || valType is null)
                return false;
            type = AppIrTypes.Map(valType);
            return true;
        }

        error = $"Unrecognized or non-canonical AppIr type '{trimmed}'.";
        return false;
    }

    /// <summary>
    /// Normalizes common legacy C# type signatures into canonical AppIr types during audits.
    /// Returns the normalized canonical type along with whether a platform leak was rewritten.
    /// </summary>
    public static (AppIrType Normalized, bool WasRewritten, string? LeakReason) AuditAndNormalize(string rawTypeName)
    {
        var trimmed = (rawTypeName ?? "").Trim();
        if (TryParseCanonical(trimmed, out var canonical, out _) && canonical is not null)
            return (canonical, false, null);

        if (trimmed.StartsWith("Task<", StringComparison.Ordinal) && trimmed.EndsWith('>'))
        {
            var inner = trimmed[5..^1].Trim();
            var (innerNorm, _, _) = AuditAndNormalize(inner);
            return (innerNorm, true, $"Unwrapped C# '{trimmed}' into canonical '{innerNorm.CanonicalName}' (use ExecutionMode.Async instead of Task<T>).");
        }

        if (trimmed is "Task" or "ValueTask" or "void")
            return (AppIrTypes.Unit, true, $"Normalized C# '{trimmed}' into canonical 'Unit'.");

        if (trimmed is "HttpResponseMessage")
            return (AppIrTypes.String, true, "Replaced C# 'HttpResponseMessage' with canonical 'String' (or closed HTTP record).");

        if (trimmed is "ReadOnlySpan<char>" or "Span<char>" or "string")
            return (AppIrTypes.String, true, $"Replaced C# '{trimmed}' with canonical 'String'.");

        if (trimmed is "ReadOnlySpan<byte>" or "Span<byte>" or "byte[]" or "ReadOnlyMemory<byte>")
            return (AppIrTypes.Bytes, true, $"Replaced C# '{trimmed}' with canonical 'Bytes'.");

        if (trimmed is "int" or "long" or "Int32")
            return (AppIrTypes.Int64, true, $"Normalized '{trimmed}' into canonical 'Int64'.");

        if (trimmed is "double" or "float" or "Double" or "Single")
            return (AppIrTypes.Float64, true, $"Normalized '{trimmed}' into canonical 'Float64'.");

        if (trimmed is "bool" or "Boolean")
            return (AppIrTypes.Bool, true, $"Normalized '{trimmed}' into canonical 'Bool'.");

        if (trimmed.EndsWith('?') && trimmed.Length > 1)
        {
            var (innerNorm, _, _) = AuditAndNormalize(trimmed[..^1]);
            return (AppIrTypes.Optional(innerNorm), true, $"Normalized nullable '{trimmed}' into canonical 'Optional<{innerNorm.CanonicalName}>'.");
        }

        throw new InvalidOperationException(
            $"Cannot normalize platform-specific type '{trimmed}' into a canonical AppIr schema type.");
    }

    private static int FindTopLevelComma(string s)
    {
        int depth = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '<') depth++;
            else if (s[i] == '>') depth--;
            else if (s[i] == ',' && depth == 0) return i;
        }
        return -1;
    }
}
