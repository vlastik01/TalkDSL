using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Parsing;
using Xunit;

namespace St2Native.Core.Tests;

public class ReleaseMessageNameTests
{
    [Fact]
    public void Release_message_named_name_does_not_collide_with_Msg_Name()
    {
        const string source = """
            SmalltalkMVUApp subclass: #NameMsgApp
                instanceVariableNames: ''
                classVariableNames: ''.

            NameMsgApp >> init [
                <protocol: 'mvu-lifecycle'>
                ^ #{ #name -> '' }
            ]

            NameMsgApp >> update: msg model: model [
                <protocol: 'mvu-lifecycle'>
                ^ msg match: #{
                    #name -> [ model at: #name putImmutable: 'x' ].
                    #_ -> [ model ]
                }
            ]

            NameMsgApp >> view: model dispatch: dispatch [
                <protocol: 'ui-views'>
                ^ Button new text: 'Go'; onTap: [ dispatch value: #name ]; yourself
            ]
            """;
        var (classes, methods) = new SmalltalkParser().ParseSource(source, "NameMsgApp.st", TargetPlatform.Shared, "App");
        var csharp = new CSharpEmitter(new SelectorMapper(new InteropConfig()), NativeEmissionMode.Release)
            .Emit(classes, methods);

        Assert.Contains("public static readonly Msg Name_ = new(\"name\");", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("public static readonly Msg Name =", csharp, StringComparison.Ordinal);
        Assert.Contains("Msg.Name_", csharp, StringComparison.Ordinal);
    }
}
