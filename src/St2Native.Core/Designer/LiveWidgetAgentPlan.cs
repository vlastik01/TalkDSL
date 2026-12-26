using System.Text.Json;
using System.Text.RegularExpressions;

namespace St2Native.Core.Designer;

/// <summary>One property-sheet change proposed by a model.</summary>
public sealed record LiveWidgetAgentEdit(string Op, string? Key = null, string? Value = null);

/// <summary>A model reply plus the edits Studio should apply to the selected widget.</summary>
public sealed record LiveWidgetAgentPlanResult(string Reply, IReadOnlyList<LiveWidgetAgentEdit> Edits);

/// <summary>Reads the JSON plan a Cursor (or other) model returns for the property sheet.</summary>
public static class LiveWidgetAgentPlan
{
    private static readonly HashSet<string> Ops = new(StringComparer.OrdinalIgnoreCase)
    {
        "set", "remove", "restore", "restore_all", "flag"
    };

    public static LiveWidgetAgentPlanResult Parse(string text)
    {
        var json = ExtractJson(text);
        if (json is null)
            return new LiveWidgetAgentPlanResult(text.Trim(), []);

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var reply = root.TryGetProperty("reply", out var r) ? r.GetString() ?? "" : text.Trim();
            var edits = new List<LiveWidgetAgentEdit>();
            if (root.TryGetProperty("edits", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var op = item.TryGetProperty("op", out var o) ? o.GetString() ?? "" : "";
                    if (!Ops.Contains(op))
                        continue;
                    var key = item.TryGetProperty("key", out var k) ? k.GetString() : null;
                    var value = item.TryGetProperty("value", out var v)
                        ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()
                        : null;
                    edits.Add(new LiveWidgetAgentEdit(op.ToLowerInvariant(), key, value));
                }
            }
            return new LiveWidgetAgentPlanResult(string.IsNullOrWhiteSpace(reply) ? "Done." : reply.Trim(), edits);
        }
        catch (JsonException)
        {
            return new LiveWidgetAgentPlanResult(text.Trim(), []);
        }
    }

    private static string? ExtractJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var fenced = Regex.Match(text, @"```(?:json)?\s*(\{[\s\S]*\})\s*```", RegexOptions.IgnoreCase);
        if (fenced.Success)
            return fenced.Groups[1].Value;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }
}
