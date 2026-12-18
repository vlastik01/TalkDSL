using System.Text.RegularExpressions;
using St2Native.Core.AppIr;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;

namespace St2Native.Core.AppIrBridge;

public sealed record AppIrLiftReport(int Methods, int StructuredMethods, int RawActions, int RawExpressions, IReadOnlyList<string> Notes);

/// <summary>Lifts a TalkDSL project (all <c>.st</c> files under a root) into an <see cref="AppIrDocument"/>.</summary>
public static class TalkDslToAppIr
{
    private static readonly string[] SkippedDirectories = { "Generated", "bin", "obj", "node_modules" };

    public static AppIrDocument LiftProject(string projectRoot, out AppIrLiftReport report)
    {
        var root = Path.GetFullPath(projectRoot);
        var files = Directory.EnumerateFiles(root, "*.st", SearchOption.AllDirectories)
            .Where(f => !IsSkipped(Path.GetRelativePath(root, f)) && !IsInNestedProject(root, f))
            .OrderBy(f => Path.GetRelativePath(root, f), StringComparer.Ordinal)
            .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f)))
            .ToList();
        var doc = LiftSources(files, out report);
        doc.Origin = new AppIrOrigin { Kind = "talkdsl", Path = root };
        return doc;
    }

    public static AppIrDocument LiftSources(IReadOnlyList<(string Path, string Text)> sources, out AppIrLiftReport report)
    {
        var parser = new SmalltalkParser();
        var parsed = sources.Select(s => (s.Path, s.Text, Result: parser.ParseSource(s.Text, s.Path))).ToList();

        var entryClass = parsed.Select(p => Regex.Match(p.Text, @"#entryClass\s*->\s*(?:#|')([A-Za-z_][A-Za-z0-9_]*)")).FirstOrDefault(m => m.Success)?.Groups[1].Value;
        var appClasses = parsed.SelectMany(p => p.Result.Classes).Where(c => c.SuperclassName.EndsWith("MVUApp", StringComparison.Ordinal)).ToList();
        var appClass = appClasses.FirstOrDefault(c => c.Name == entryClass) ?? appClasses.FirstOrDefault();

        var doc = new AppIrDocument
        {
            Name = appClass is null ? (entryClass ?? "App") : StripSuffix(appClass.Name, "App"),
            Pattern = "mvu"
        };
        if (appClass is not null)
            doc.App = new AppIrApp { ClassName = appClass.Name, Superclass = appClass.SuperclassName };

        var notes = new List<string>();
        int methods = 0, structured = 0;
        foreach (var (path, text, result) in parsed)
        {
            var file = new AppIrFile { Path = path };
            var spans = result.Classes.Select(c => (c.StartOffset, c.EndOffset, Node: (object)c))
                .Concat(result.Methods.Select(m => (m.StartOffset, m.EndOffset, Node: (object)m)))
                .OrderBy(s => s.StartOffset)
                .ToList();
            int cursor = 0;
            foreach (var (start, end, node) in spans)
            {
                if (start < cursor)
                {
                    notes.Add($"{path}: overlapping definition at offset {start}; kept as text.");
                    continue;
                }
                if (start > cursor) file.Items.Add(new AppIrTextItem { Text = text[cursor..start] });
                if (node is ClassNode cls)
                {
                    file.Items.Add(new AppIrClassItem
                    {
                        Name = cls.Name,
                        Superclass = cls.SuperclassName,
                        InstanceVariables = cls.InstanceVariables,
                        ClassVariables = cls.ClassVariables,
                        Source = cls.RawSource
                    });
                }
                else
                {
                    var method = (MethodNode)node;
                    methods++;
                    var item = LiftMethod(method, doc, notes);
                    if (item.Role != "raw") structured++;
                    file.Items.Add(item);
                }
                cursor = end;
            }
            if (cursor < text.Length) file.Items.Add(new AppIrTextItem { Text = text[cursor..] });
            doc.Files.Add(file);
        }

        foreach (var diag in AppIrPrimitiveLinker.Link(doc, Primitives.CanonicalPrimitiveCatalog.BuiltIn))
            notes.Add(diag.ToString());

        var rawActions = doc.App?.Update?.Actions.Count(a => a.Body.Style == "raw") ?? 0;
        var rawExprs = CountRawExpressions(doc);
        report = new AppIrLiftReport(methods, structured, rawActions, rawExprs, notes);
        return doc;
    }

    private static AppIrMethodItem LiftMethod(MethodNode method, AppIrDocument doc, List<string> notes)
    {
        var item = new AppIrMethodItem
        {
            Class = method.ClassName,
            ClassSide = method.IsClassSide,
            Selector = method.Selector,
            Parameters = method.Parameters,
            Protocol = method.Protocol == "as yet unclassified" ? null : method.Protocol,
            Role = "raw",
            Source = method.RawSource
        };

        var app = doc.App;
        if (app is null || method.ClassName != app.ClassName || method.IsClassSide)
            return item;

        var inner = MethodInner(method.RawSource);
        StxBody? body = null;
        string? error = null;
        if (inner is null || !StSyntax.TryParseBody(inner, out body, out error) || body is null)
        {
            notes.Add($"{method.ClassName}>>{method.Selector}: kept raw (parse: {error ?? "no body"}).");
            return item;
        }
        if (body.HasComments)
        {
            notes.Add($"{method.ClassName}>>{method.Selector}: kept raw (contains comments).");
            return item;
        }
        var expectedPragmas = item.Protocol is null ? Array.Empty<string>() : new[] { $"protocol: '{item.Protocol}'" };
        if (!body.Pragmas.SequenceEqual(expectedPragmas))
            return item;

        string? role = method.Selector switch
        {
            "init" when method.Parameters.Count == 0 && app.State.Count == 0 => TryLiftInit(body, app) ? "init" : null,
            "update:model:" when app.Update is null => TryLiftUpdate(body, method, app) ? "update" : null,
            _ when method.Selector.EndsWith("dispatch:", StringComparison.Ordinal) && app.Views.All(v => v.Name != method.Selector)
                => TryLiftView(body, method, app) ? "view" : null,
            _ => null
        };
        if (role is null) return item;

        var candidate = new AppIrMethodItem
        {
            Class = item.Class,
            Selector = item.Selector,
            Parameters = item.Parameters,
            Protocol = item.Protocol,
            Role = role
        };
        if (!PrintsBack(candidate, doc, body))
        {
            Undo(role, method.Selector, app);
            notes.Add($"{method.ClassName}>>{method.Selector}: kept raw (structured form did not print back identically).");
            return item;
        }
        candidate.Source = method.RawSource;
        return candidate;
    }

    private static bool TryLiftInit(StxBody body, AppIrApp app)
    {
        if (body.Temporaries.Count > 0 || body.Statements is not [StxReturn { Value: StxDictionary dict }]) return false;
        var fields = new List<AppIrField>();
        foreach (var entry in dict.Items)
        {
            if (!AppIrTalkDslCodec.IsAssociation(entry, out var name, out var value)) return false;
            var initial = AppIrTalkDslCodec.LiftExpr(value, new AppIrCodecScope());
            fields.Add(new AppIrField { Name = name, Type = AppIrTalkDslCodec.InferType(initial), Initial = initial });
        }
        app.State = fields;
        return true;
    }

    private static bool TryLiftUpdate(StxBody body, MethodNode method, AppIrApp app)
    {
        if (method.Parameters.Count != 2 || body.Temporaries.Count != 2 || body.Statements.Count != 3) return false;
        var msg = method.Parameters[0];
        var model = method.Parameters[1];
        var rawType = body.Temporaries[0];
        var msgType = body.Temporaries[1];
        if (body.Statements[2] is not StxReturn { Value: StxSend { Selector: "match:", Receiver: StxVariable on, Arguments: [StxDictionary cases] } } || on.Name != msgType)
            return false;

        var update = new AppIrUpdate { MessageParameter = msg, ModelParameter = model };
        var scope = new AppIrCodecScope(Model: model, Msg: msg);
        foreach (var entry in cases.Items)
        {
            if (!AppIrTalkDslCodec.IsAssociation(entry, out var name, out var value) || value is not StxBlock block) return false;
            var opBlock = AppIrTalkDslCodec.LiftOpBlock(block, scope);
            if (name == "_")
                update.Default = opBlock;
            else
                update.Actions.Add(new AppIrAction { Name = name, Body = opBlock });
        }
        if (rawType != "rawType" || msgType != "msgType") return false;
        app.Update = update;
        return true;
    }

    private static bool TryLiftView(StxBody body, MethodNode method, AppIrApp app)
    {
        if (body.Temporaries.Count > 0 || body.Statements is not [StxReturn { Value: var rootNode }] || method.Parameters.Count == 0) return false;
        var scope = ViewScope(method.Parameters);
        var root = AppIrTalkDslCodec.LiftExpr(rootNode, scope);
        if (root is AppIrRawExpr) return false;
        app.Views.Add(new AppIrView { Name = method.Selector, Parameters = method.Parameters, Root = root });
        return true;
    }

    internal static AppIrCodecScope ViewScope(IReadOnlyList<string> parameters)
        => new(Model: parameters[0], Dispatch: parameters.Count > 1 ? parameters[^1] : null);

    private static void Undo(string role, string selector, AppIrApp app)
    {
        switch (role)
        {
            case "init": app.State = new List<AppIrField>(); break;
            case "update": app.Update = null; break;
            case "view": app.Views.RemoveAll(v => v.Name == selector); break;
        }
    }

    private static bool PrintsBack(AppIrMethodItem candidate, AppIrDocument doc, StxBody original)
    {
        try
        {
            var printed = AppIrToTalkDsl.PrintMethod(candidate, doc);
            var reparsed = new SmalltalkParser().ParseSource(printed).Methods;
            if (reparsed.Count != 1 || reparsed[0].Selector != candidate.Selector) return false;
            var inner = MethodInner(reparsed[0].RawSource);
            if (inner is null || !StSyntax.TryParseBody(inner, out var body, out _) || body is null) return false;
            return StSyntax.Dump(body) == StSyntax.Dump(original);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Text between the method's opening <c>[</c> and its final <c>]</c>.</summary>
    public static string? MethodInner(string rawMethod)
    {
        var open = rawMethod.IndexOf('[');
        var close = rawMethod.LastIndexOf(']');
        return open < 0 || close <= open ? null : rawMethod[(open + 1)..close];
    }

    private static int CountRawExpressions(AppIrDocument doc)
    {
        if (doc.App is null) return 0;
        int count = 0;
        void Visit(AppIrExpr? e)
        {
            switch (e)
            {
                case null: return;
                case AppIrRawExpr: count++; return;
                case AppIrListExpr l: l.Items.ForEach(Visit); return;
                case AppIrRecordExpr r: r.Fields.ForEach(f => Visit(f.Value)); return;
                case AppIrUnaryExpr u: Visit(u.Operand); return;
                case AppIrBinaryExpr b: Visit(b.Left); Visit(b.Right); return;
                case AppIrIfExpr i: Visit(i.Condition); Visit(i.Then); Visit(i.Else); return;
                case AppIrWidgetExpr w: w.Members.ForEach(m => { Visit(m.Value); Visit(m.Child); }); return;
                case AppIrDispatchExpr d: d.Payload?.ForEach(p => Visit(p.Value)); return;
                case AppIrViewRefExpr v: v.Args.ForEach(Visit); return;
                case AppIrMatchExpr m: Visit(m.On); m.Cases.ForEach(c => Visit(c.Body)); return;
            }
        }
        doc.App.State.ForEach(f => Visit(f.Initial));
        doc.App.Views.ForEach(v => Visit(v.Root));
        return count;
    }

    /// <summary>True when the file belongs to another TalkDSL project nested below <paramref name="root"/>.</summary>
    private static bool IsInNestedProject(string root, string file)
    {
        for (var dir = Path.GetDirectoryName(file); dir is not null && dir.Length > root.Length; dir = Path.GetDirectoryName(dir))
        {
            if (Path.GetFileName(dir) != "Projects" && File.Exists(Path.Combine(dir, "Projects", "Projects.st")))
                return true;
        }
        return false;
    }

    private static bool IsSkipped(string relativePath)
        => relativePath.Replace('\\', '/').Split('/').Any(part => SkippedDirectories.Contains(part, StringComparer.Ordinal) || part.StartsWith('.'));

    private static string StripSuffix(string name, string suffix)
        => name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal) ? name[..^suffix.Length] : name;
}
