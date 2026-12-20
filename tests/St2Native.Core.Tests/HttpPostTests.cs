using St2Native.Core.Ast;
using St2Native.Core.Interpreter;
using Xunit;

namespace St2Native.Core.Tests;

public class HttpPostTests
{
    [Fact]
    public void Json_field_unescapes_and_post_returns_a_task()
    {
        var interp = new SmalltalkInterpreter(
            Path.GetTempPath(),
            new List<ClassNode>(),
            new List<MethodNode>());

        Assert.Equal("hi\nthere", interp.Evaluate("'{\"content\":\"hi\\nthere\"}' jsonField: 'content'"));
        Assert.IsType<StTask>(interp.Evaluate("Http post: 'http://127.0.0.1:1' headers: #{ } body: '{}'"));
    }
}
