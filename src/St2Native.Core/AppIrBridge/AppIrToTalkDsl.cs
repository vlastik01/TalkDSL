using System.Text;
using St2Native.Core.AppIr;

namespace St2Native.Core.AppIrBridge;

/// <summary>Prints an <see cref="AppIrDocument"/> back to TalkDSL <c>.st</c> files.</summary>
public static class AppIrToTalkDsl
{
    /// <summary>Writes every file of the document under <paramref name="projectRoot"/>; returns the written paths.</summary>
    public static IReadOnlyList<string> WriteProject(AppIrDocument document, string projectRoot)
    {
        var errors = AppIrDocumentValidator.Validate(document).Where(d => d.IsError).ToList();
        if (errors.Count > 0)
            throw new InvalidOperationException("AppIr document is invalid:\n" + string.Join("\n", errors.Select(e => "  " + e)));

        var written = new List<string>();
        foreach (var file in document.Files)
        {
            var target = Path.GetFullPath(Path.Combine(projectRoot, file.Path));
            if (!target.StartsWith(Path.GetFullPath(projectRoot), StringComparison.Ordinal))
                throw new InvalidOperationException($"File path escapes the project root: {file.Path}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, PrintFile(file, document));
            written.Add(target);
        }
        return written;
    }

    /// <summary>
    /// Copies the non-<c>.st</c> files a TalkDSL project needs to build (interop config, assets, platform
    /// sources) from <paramref name="sourceRoot"/>; returns the number of files copied.
    /// </summary>
    public static int CopySupportFiles(string sourceRoot, string targetRoot)
    {
        var source = Path.GetFullPath(sourceRoot);
        var target = Path.GetFullPath(targetRoot);
        if (string.Equals(source.TrimEnd('/', '\\'), target.TrimEnd('/', '\\'), StringComparison.Ordinal) || !Directory.Exists(source))
            return 0;
        int copied = 0;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            var parts = rel.Replace('\\', '/').Split('/');
            if (parts.Any(p => p is "Generated" or "bin" or "obj" || p.StartsWith('.'))
                || rel.EndsWith(".st", StringComparison.Ordinal)
                || rel.EndsWith(".appir.json", StringComparison.Ordinal)
                || parts[^1] == "appir.schema.json")
                continue;
            var dest = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
            copied++;
        }
        return copied;
    }

    /// <summary>The TalkDSL project a document belongs to: the document's folder when it is a project root, else a TalkDSL origin.</summary>
    public static string? FindSupportRoot(AppIrDocument document, string documentPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(documentPath));
        if (dir is not null && File.Exists(Path.Combine(dir, "Projects", "Projects.st")))
            return dir;
        return document.Origin is { Kind: "talkdsl", Path: { } origin } && Directory.Exists(origin) ? origin : null;
    }

    public static string PrintFile(AppIrFile file, AppIrDocument document)
    {
        var sb = new StringBuilder();
        foreach (var item in file.Items)
        {
            switch (item)
            {
                case AppIrTextItem text:
                    sb.Append(text.Text);
                    break;
                case AppIrClassItem cls:
                    sb.Append(PrintClass(cls));
                    break;
                case AppIrMethodItem method:
                    sb.Append(PrintMethod(method, document));
                    break;
            }
        }
        return sb.ToString();
    }

    public static string PrintClass(AppIrClassItem cls)
    {
        if (cls.Source is not null)
        {
            var parsed = new Parsing.SmalltalkParser().ParseSource(cls.Source).Classes;
            if (parsed.Count == 1 && parsed[0].Name == cls.Name && parsed[0].SuperclassName == cls.Superclass
                && parsed[0].InstanceVariables.SequenceEqual(cls.InstanceVariables) && parsed[0].ClassVariables.SequenceEqual(cls.ClassVariables))
                return cls.Source;
        }
        return $"{cls.Superclass} subclass: #{cls.Name}\n" +
               $"    instanceVariableNames: '{string.Join(" ", cls.InstanceVariables)}'\n" +
               $"    classVariableNames: '{string.Join(" ", cls.ClassVariables)}'.";
    }

    public static string PrintMethod(AppIrMethodItem method, AppIrDocument document)
    {
        if (method.Role == "raw")
            return method.Source ?? throw new InvalidOperationException($"Raw method {method.Class}>>{method.Selector} has no source.");

        var app = document.App ?? throw new InvalidOperationException($"Method {method.Selector} has role '{method.Role}' but the document has no app.");
        IReadOnlyList<string> temps;
        IReadOnlyList<StxNode> statements;
        switch (method.Role)
        {
            case "init":
                temps = Array.Empty<string>();
                statements = new StxNode[]
                {
                    new StxReturn(new StxDictionary(app.State
                        .Select(f => AppIrTalkDslCodec.Association(f.Name, AppIrTalkDslCodec.LowerExpr(f.Initial, new AppIrCodecScope())))
                        .ToList()))
                };
                break;
            case "update":
                (temps, statements) = UpdateBody(app.Update ?? throw new InvalidOperationException("Method has role 'update' but the app has no update section."));
                break;
            case "view":
            {
                var view = app.Views.FirstOrDefault(v => v.Name == method.Selector)
                           ?? throw new InvalidOperationException($"No view named '{method.Selector}'.");
                temps = Array.Empty<string>();
                statements = new StxNode[] { new StxReturn(AppIrTalkDslCodec.LowerExpr(view.Root, TalkDslToAppIr.ViewScope(view.Parameters))) };
                break;
            }
            default:
                throw new InvalidOperationException($"Unknown method role '{method.Role}'.");
        }

        var sb = new StringBuilder();
        sb.Append(method.Class).Append(method.ClassSide ? " class >> " : " >> ").Append(Header(method.Selector, method.Parameters)).AppendLine(" [");
        if (method.Protocol is not null)
            sb.Append("    <protocol: '").Append(method.Protocol).AppendLine("'>");
        sb.Append(StSyntax.PrintStatements(temps, statements, 1));
        sb.Append(']');
        var canonical = sb.ToString();
        return method.Source is not null && SameMethod(method.Source, canonical) ? method.Source : canonical;
    }

    private static bool SameMethod(string a, string b)
    {
        var parser = new Parsing.SmalltalkParser();
        var ma = parser.ParseSource(a).Methods;
        var mb = parser.ParseSource(b).Methods;
        if (ma.Count != 1 || mb.Count != 1 || ma[0].Selector != mb[0].Selector || ma[0].ClassName != mb[0].ClassName
            || ma[0].IsClassSide != mb[0].IsClassSide || ma[0].Protocol != mb[0].Protocol || !ma[0].Parameters.SequenceEqual(mb[0].Parameters))
            return false;
        var ia = TalkDslToAppIr.MethodInner(ma[0].RawSource);
        var ib = TalkDslToAppIr.MethodInner(mb[0].RawSource);
        return ia is not null && ib is not null
            && StSyntax.TryParseBody(ia, out var ba, out _) && StSyntax.TryParseBody(ib, out var bb, out _)
            && !ba!.HasComments && StSyntax.Dump(ba) == StSyntax.Dump(bb!);
    }

    private static (IReadOnlyList<string> Temps, IReadOnlyList<StxNode> Statements) UpdateBody(AppIrUpdate update)
    {
        var msg = update.MessageParameter;
        var scope = new AppIrCodecScope(Model: update.ModelParameter, Msg: msg);
        var cases = update.Actions
            .Select(a => AppIrTalkDslCodec.Association(a.Name, AppIrTalkDslCodec.LowerOpBlock(a.Body, scope)))
            .ToList();
        if (update.Default is not null)
            cases.Add(AppIrTalkDslCodec.Association("_", AppIrTalkDslCodec.LowerOpBlock(update.Default, scope)));

        var statements = new StxNode[]
        {
            new StxAssign("rawType", new StxSend(new StxVariable(msg), "at:", new[] { AppIrTalkDslCodec.Symbol("type") })),
            new StxAssign("msgType", new StxSend(
                new StxSend(new StxVariable("rawType"), "==", new StxNode[] { new StxLiteral(StxLiteralKind.Nil, "nil") }),
                "ifTrue:ifFalse:",
                new StxNode[] { AppIrTalkDslCodec.Block(new StxVariable(msg)), AppIrTalkDslCodec.Block(new StxVariable("rawType")) })),
            new StxReturn(new StxSend(new StxVariable("msgType"), "match:", new StxNode[] { new StxDictionary(cases) }))
        };
        return (new[] { "rawType", "msgType" }, statements);
    }

    public static string Header(string selector, IReadOnlyList<string> parameters)
    {
        if (parameters.Count == 0) return selector;
        if (StSyntax.IsBinary(selector)) return selector + " " + parameters[0];
        var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != parameters.Count)
            throw new InvalidOperationException($"Selector '{selector}' does not match {parameters.Count} parameter(s).");
        return string.Join(" ", parts.Select((p, i) => $"{p}: {parameters[i]}"));
    }
}
