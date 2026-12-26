using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace St2Native.Core.Designer;

/// <summary>Edits the property sheet can apply for the selected widget.</summary>
public interface ILiveWidgetSheetTools
{
    string Describe();
    string ListProperties();
    string SetProperty(string key, string value);
    string RemoveProperty(string key);
    string RestoreProperty(string key);
    string RestoreAll();
}

/// <summary>
/// Property-sheet agent: talks to the user's OpenAI-compatible Responses API and may only
/// call the selected widget's sheet tools.
/// </summary>
public sealed class LiveWidgetSheetAgent
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _model;
    private readonly string _baseUrl;

    public LiveWidgetSheetAgent(HttpClient http, string apiKey, string model, string baseUrl)
    {
        _http = http;
        _apiKey = apiKey.Trim();
        _model = string.IsNullOrWhiteSpace(model) ? "gpt-6-luna" : model.Trim();
        _baseUrl = (string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.Trim()).TrimEnd('/');
    }

    public async Task<string> RunAsync(
        ILiveWidgetSheetTools tools,
        List<JsonNode> conversation,
        string userMessage,
        CancellationToken cancellationToken = default)
    {
        conversation.Add(new JsonObject { ["role"] = "user", ["content"] = userMessage });
        const int maxRounds = 8;
        for (var round = 0; round < maxRounds; round++)
        {
            using var response = await SendAsync(tools, conversation, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return $"The model request failed ({(int)response.StatusCode}): {TrimError(body)}";

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
                return "The model returned no output.";

            var calls = new List<(string CallId, string Name, string Arguments)>();
            foreach (var item in output.EnumerateArray())
            {
                conversation.Add(JsonNode.Parse(item.GetRawText())!);
                if (item.TryGetProperty("type", out var type) && type.GetString() == "function_call")
                {
                    calls.Add((
                        item.GetProperty("call_id").GetString() ?? "",
                        item.GetProperty("name").GetString() ?? "",
                        item.TryGetProperty("arguments", out var args) ? args.GetString() ?? "{}" : "{}"));
                }
            }

            if (calls.Count == 0)
                return ReadText(doc.RootElement) ?? "Done.";

            foreach (var call in calls)
            {
                var result = Execute(tools, call.Name, call.Arguments);
                conversation.Add(new JsonObject
                {
                    ["type"] = "function_call_output",
                    ["call_id"] = call.CallId,
                    ["output"] = result
                });
            }
        }
        return "Stopped after too many tool calls.";
    }

    private async Task<HttpResponseMessage> SendAsync(ILiveWidgetSheetTools tools, List<JsonNode> conversation, CancellationToken cancellationToken)
    {
        var payload = new JsonObject
        {
            ["model"] = _model,
            ["instructions"] = Instructions(tools),
            ["tools"] = ToolSpecs(),
            ["input"] = new JsonArray(conversation.Select(n => n.DeepClone()).ToArray())
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/responses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static string Instructions(ILiveWidgetSheetTools tools) =>
        "You edit only the widget currently selected in the TalkDSL property sheet. " +
        "Use the tools for every read or change. Do not invent property names. " +
        "If the user asks to restore a value, call restore_property or restore_all. " +
        "Color values must be a hex color, a color name, or the existing expression such as an AppThemeBinding. " +
        "Never write a thickness or unrelated code into a color property. " +
        "After the tools finish, reply in one or two short sentences.\n\n" +
        tools.Describe();

    private static JsonArray ToolSpecs() =>
    [
        Tool("list_properties", "List the selected widget's current properties and original values.", []),
        Tool("set_property", "Set one property on the selected widget.",
            [("key", "Property name, e.g. padding or borderColor"), ("value", "New value as source text")]),
        Tool("remove_property", "Remove one property from the selected widget.",
            [("key", "Property name")]),
        Tool("restore_property", "Restore one property to the value it had when this widget was selected.",
            [("key", "Property name")]),
        Tool("restore_all", "Restore every property to the values from when this widget was selected.", [])
    ];

    private static JsonObject Tool(string name, string description, (string Name, string Description)[] args)
    {
        var props = new JsonObject();
        var required = new JsonArray();
        foreach (var (n, d) in args)
        {
            props[n] = new JsonObject { ["type"] = "string", ["description"] = d };
            required.Add(n);
        }
        return new JsonObject
        {
            ["type"] = "function",
            ["name"] = name,
            ["description"] = description,
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = props,
                ["required"] = required,
                ["additionalProperties"] = false
            }
        };
    }

    private static string Execute(ILiveWidgetSheetTools tools, string name, string arguments)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments);
            var root = doc.RootElement;
            string Arg(string key) => root.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";
            return name switch
            {
                "list_properties" => tools.ListProperties(),
                "set_property" => tools.SetProperty(Arg("key"), Arg("value")),
                "remove_property" => tools.RemoveProperty(Arg("key")),
                "restore_property" => tools.RestoreProperty(Arg("key")),
                "restore_all" => tools.RestoreAll(),
                _ => $"Unknown tool '{name}'."
            };
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static string? ReadText(JsonElement root)
    {
        if (root.TryGetProperty("output_text", out var text) && text.ValueKind == JsonValueKind.String)
        {
            var s = text.GetString();
            if (!string.IsNullOrWhiteSpace(s))
                return s;
        }
        if (!root.TryGetProperty("output", out var output))
            return null;
        var sb = new StringBuilder();
        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("type", out var type) || type.GetString() != "message")
                continue;
            if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var part in content.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var t))
                    sb.Append(t.GetString());
            }
        }
        return sb.Length == 0 ? null : sb.ToString();
    }

    private static string TrimError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.TryGetProperty("message", out var msg))
                return msg.GetString() ?? body;
        }
        catch { /* raw body */ }
        return body.Length > 240 ? body[..240] : body;
    }
}
