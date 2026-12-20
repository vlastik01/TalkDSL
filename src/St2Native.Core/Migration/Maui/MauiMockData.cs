using System.Text;
using System.Text.Json;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Per-output <c>talkdsl.mocks.json</c>: model key → JSON value used as the ViewModel default when the
/// original data comes from a backend, device, or service the migration cannot follow
/// (IoT sensors, chart builders). Keys starting with <c>$</c> are comments.
/// Objects become <c>#{ #k -&gt; v }</c>, arrays <c>#( … )</c>.
/// </summary>
public static class MauiMockData
{
    public const string FileName = "talkdsl.mocks.json";

    public static void Apply(MauiProjectInfo project, string outputDir)
    {
        var path = Path.Combine(outputDir, FileName);
        if (!File.Exists(path))
            return;
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            project.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Warning, path, null, "MockData",
                $"{FileName} is not valid JSON: {ex.Message}"));
            return;
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return;
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (entry.Name.StartsWith('$'))
                    continue;
                var literal = ToLiteral(entry.Value);
                var applied = false;
                foreach (var prop in project.Pages
                             .Select(p => p.ViewModel)
                             .Where(vm => vm is not null)
                             .SelectMany(vm => vm!.Properties)
                             .Where(p => p.Key.Equals(entry.Name, StringComparison.Ordinal)))
                {
                    prop.TalkDSLDefault = literal;
                    if (entry.Value.ValueKind == JsonValueKind.Array)
                        prop.IsCollection = true;
                    applied = true;
                }
                if (!applied)
                    project.Diagnostics.Add(new MauiMigrationDiagnostic(
                        MauiDiagnosticSeverity.Warning, path, null, "MockData",
                        $"{FileName}: no ViewModel property has model key #{entry.Name}."));
            }
        }
    }

    public static string ToLiteral(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return MauiNaming.EscapeSmalltalkString(value.GetString() ?? "");
            case JsonValueKind.Number:
                return value.GetRawText();
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Array:
                return "#( " + string.Join(" ", value.EnumerateArray().Select(ToLiteral)) + " )";
            case JsonValueKind.Object:
            {
                var sb = new StringBuilder("#{ ");
                sb.Append(string.Join(". ", value.EnumerateObject().Select(p => "#" + p.Name + " -> " + ToLiteral(p.Value))));
                return sb.Append(" }").ToString();
            }
            default:
                return "nil";
        }
    }
}
