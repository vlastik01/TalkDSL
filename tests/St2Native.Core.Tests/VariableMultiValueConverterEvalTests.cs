using System.Collections;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class VariableMultiValueConverterEvalTests
{
    [Fact]
    public void Empty_array_addImmutable_with_parenthesized_arg_is_not_misparsed_as_array_literal()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vmv-eval-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Probe.st"), """
                Object subclass: #Probe
                    instanceVariableNames: ''
                    classVariableNames: ''.

                Probe >> run [
                    | model allVals anyVals gtVals |
                    model := #{
                        #a1 -> true. #a2 -> true.
                        #b1 -> false. #b2 -> false.
                        #g1 -> false. #g2 -> false. #g3 -> true. #g4 -> true
                    }.
                    allVals := (#( ) addImmutable: (model at: #a1)) addImmutable: (model at: #a2).
                    anyVals := (#( ) addImmutable: (model at: #b1)) addImmutable: (model at: #b2).
                    gtVals := (((#( ) addImmutable: (model at: #g1))
                        addImmutable: (model at: #g2))
                        addImmutable: (model at: #g3))
                        addImmutable: (model at: #g4).
                    ^ #{
                        #all -> (allVals variableMultiAll).
                        #any -> (anyVals variableMultiAny).
                        #gt -> (gtVals variableMultiGreaterThan: 2).
                        #allSize -> (allVals size).
                        #anySize -> (anyVals size).
                        #gtSize -> (gtVals size)
                    }
                ].
                """);

            var ws = new SmalltalkWorkspace(dir);
            var probe = ws.Interpreter.Instantiate("Probe");
            var res = Assert.IsAssignableFrom<IDictionary>(ws.Interpreter.SendMessage(probe, "run"));
            object? At(string name)
            {
                foreach (DictionaryEntry e in res)
                {
                    if (e.Key?.ToString() == name || e.Key?.ToString() == "#" + name)
                        return e.Value;
                }
                return null;
            }

            Assert.Equal(2, Convert.ToInt32(At("allSize")));
            Assert.Equal(2, Convert.ToInt32(At("anySize")));
            Assert.Equal(4, Convert.ToInt32(At("gtSize")));
            Assert.Equal(true, At("all"));
            Assert.Equal(false, At("any"));
            Assert.Equal(false, At("gt"));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
