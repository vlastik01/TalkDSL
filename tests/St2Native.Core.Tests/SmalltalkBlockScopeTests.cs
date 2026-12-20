using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using Xunit;

namespace St2Native.Core.Tests;

public class SmalltalkBlockScopeTests
{
    [Fact]
    public void Block_assignment_to_outer_temp_is_visible_after_the_block()
    {
        const string source = """
            Object subclass: #Demo
                instanceVariableNames: ''
                classVariableNames: ''.

            Demo >> lookup: key [
                | found |
                found isNil ifTrue: [ found := (#{ #a -> 'Alpha' }) at: key ].
                ^ found isNil ifTrue: [ key asString ] ifFalse: [ found ]
            ]

            Demo >> parameterDoesNotLeak [
                | x |
                x := 1.
                [ :x | x ] value: 5.
                ^ x
            ]
            """;

        var parsed = new SmalltalkParser().ParseSource(source, "App.st");
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), parsed.Classes, parsed.Methods);
        var demo = interp.Evaluate("Demo new");

        Assert.Equal("Alpha", interp.SendMessage(demo, "lookup:", new StSymbol("a")));
        Assert.Equal("b", interp.SendMessage(demo, "lookup:", new StSymbol("b")));
        Assert.Equal(1L, Convert.ToInt64(interp.SendMessage(demo, "parameterDoesNotLeak")));
        Assert.Equal("desktop", interp.Evaluate("'' currentIdiom"));
    }
}
