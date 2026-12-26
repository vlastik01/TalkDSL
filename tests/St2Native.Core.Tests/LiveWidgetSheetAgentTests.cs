using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using St2Native.Core.Designer;
using Xunit;

namespace St2Native.Core.Tests;

public class LiveWidgetSheetAgentTests
{
    [Fact]
    public void Guard_rejects_thickness_written_as_a_color()
    {
        Assert.NotNull(LiveWidgetEditGuard.Check("borderColor", "thick 1"));
        Assert.Null(LiveWidgetEditGuard.Check("borderColor", "'{AppThemeBinding Light=#E3E0EC, Dark=#353146}'"));
        Assert.Null(LiveWidgetEditGuard.Check("borderColor", "#FFFFFF"));
        Assert.Null(LiveWidgetEditGuard.Check("padding", "20"));
    }

    [Fact]
    public async Task Agent_applies_a_tool_call_then_returns_the_model_reply()
    {
        var tools = new FakeTools();
        var handler = new ScriptedHandler(
            """
            {"output":[{"type":"function_call","call_id":"c1","name":"set_property","arguments":"{\"key\":\"padding\",\"value\":\"20\"}"}]}
            """,
            """
            {"output_text":"Set padding to 20.","output":[{"type":"message","content":[{"text":"Set padding to 20."}]}]}
            """);
        using var http = new HttpClient(handler);
        var agent = new LiveWidgetSheetAgent(http, "sk-test", "gpt-6-luna", "https://example.test/v1");
        var conversation = new List<JsonNode>();

        var reply = await agent.RunAsync(tools, conversation, "set padding to 20");

        Assert.Equal("Set padding to 20.", reply);
        Assert.Equal(("padding", "20"), tools.LastSet);
        Assert.Equal(2, handler.Calls);
        Assert.All(handler.AuthHeaders, h => Assert.Equal("Bearer sk-test", h));
    }

    private sealed class FakeTools : ILiveWidgetSheetTools
    {
        public (string Key, string Value)? LastSet { get; private set; }
        public string Describe() => "Selected Card.";
        public string ListProperties() => "padding=14";
        public string SetProperty(string key, string value)
        {
            LastSet = (key, value);
            return $"Set {key} to {value}.";
        }
        public string RemoveProperty(string key) => $"Removed {key}.";
        public string RestoreProperty(string key) => $"Restored {key}.";
        public string RestoreAll() => "Restored.";
    }

    private sealed class ScriptedHandler(params string[] bodies) : HttpMessageHandler
    {
        private int _index;
        public int Calls => _index;
        public List<string> AuthHeaders { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            AuthHeaders.Add(request.Headers.Authorization?.ToString() ?? "");
            var body = bodies[Math.Min(_index, bodies.Length - 1)];
            _index++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
