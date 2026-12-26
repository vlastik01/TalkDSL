using St2Native.Core.AppIrBridge;
using St2Native.Core.Ast;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace St2Native.Core.Emitters;

internal sealed class NativeComposeException(string message) : Exception(message);

internal sealed class NativeComposeField
{
    public required string Name { get; init; }
    public required string KotlinType { get; set; }
    public required string DefaultKotlin { get; set; }
    public StxNode? Initial { get; set; }
}

internal sealed class NativeComposeRecord
{
    public required string Name { get; init; }
    public List<NativeComposeField> Fields { get; } = new();
}

internal sealed class NativeComposeMethod
{
    public required MethodNode Node { get; init; }
    public required StxBody Body { get; init; }
    public bool IsView { get; set; }
    public string KotlinName { get; init; } = "";
}

internal sealed class NativeComposeApp
{
    public required string ClassName { get; init; }
    public required string ModelType { get; init; }
    public List<NativeComposeField> Fields { get; } = new();
    public List<NativeComposeMethod> Methods { get; } = new();
    public NativeComposeMethod? Init { get; set; }
    public NativeComposeMethod? Update { get; set; }
    public NativeComposeMethod? View { get; set; }
}

internal sealed class NativeComposeProgram
{
    public required string ProjectName { get; init; }
    public required string EntryClass { get; init; }
    public required string PackageName { get; init; }
    public required string AppModelType { get; init; }
    public List<NativeComposeApp> Apps { get; } = new();
    public List<NativeComposeRecord> Records { get; } = new();
    public List<StandaloneMvuAnalyzer.MsgShape> Messages { get; } = new();
    public Dictionary<string, NativeComposeMethod> Helpers { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> FieldTypes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> RecordByKeySet { get; } = new(StringComparer.Ordinal);

    public NativeComposeApp Entry => Apps.First(a => a.ClassName == EntryClass);

    public static NativeComposeProgram Lift(
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        ResolvedProjectSpec? spec)
    {
        var projectName = spec?.Definition.Name ?? "TalkDSLApp";
        var mvu = classes
            .Where(c => c.SuperclassName == "SmalltalkMVUApp" || c.SuperclassName.EndsWith("MVUApp", StringComparison.Ordinal))
            .Where(c => c.Platform is not (TargetPlatform.macOS or TargetPlatform.Windows))
            .ToList();
        if (mvu.Count == 0)
            throw new NativeComposeException("NativeUI emit needs at least one SmalltalkMVUApp class.");

        var entry = spec?.Definition.EntryClass;
        if (string.IsNullOrWhiteSpace(entry) || mvu.All(c => c.Name != entry))
            entry = mvu[0].Name;

        var program = new NativeComposeProgram
        {
            ProjectName = projectName,
            EntryClass = entry!,
            PackageName = NativeComposeBrand.PackageFor(projectName),
            AppModelType = entry + "Model"
        };

        program.Messages.AddRange(CollectMessages(methods.Where(m => mvu.Any(c => c.Name == m.ClassName))));

        foreach (var cls in mvu.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            var app = new NativeComposeApp
            {
                ClassName = cls.Name,
                ModelType = cls.Name + "Model"
            };
            foreach (var method in methods.Where(m => m.ClassName == cls.Name && !m.IsClassSide))
            {
                if (!TryParse(method, out var parsed))
                    throw new NativeComposeException($"NativeUI could not parse {cls.Name}>>{method.Selector}.");
                var lifted = new NativeComposeMethod
                {
                    Node = method,
                    Body = parsed,
                    IsView = IsViewMethod(method, parsed),
                    KotlinName = KotlinMethodName(cls.Name, method)
                };
                app.Methods.Add(lifted);
                if (method.Selector == "init") app.Init = lifted;
                else if (method.Selector == "update:model:") app.Update = lifted;
                else if (method.Selector is "view:dispatch:" or "render:") app.View = lifted;
            }
            if (app.Init is null)
                throw new NativeComposeException($"NativeUI needs {cls.Name}>>init.");
            program.Apps.Add(app);
        }

        foreach (var cls in classes.Where(c => mvu.All(a => a.Name != c.Name)))
        {
            foreach (var method in methods.Where(m => m.ClassName == cls.Name))
            {
                if (BuiltInClassCatalog.IsWidgetClass(cls.Name) && (method.BodySource ?? "").Contains("<primitive:", StringComparison.Ordinal))
                    continue;
                if (!TryParse(method, out var parsed))
                    continue;
                var lifted = new NativeComposeMethod
                {
                    Node = method,
                    Body = parsed,
                    IsView = IsViewMethod(method, parsed),
                    KotlinName = KotlinMethodName(cls.Name, method)
                };
                program.Helpers[HelperKey(cls.Name, method.IsClassSide, method.Selector)] = lifted;
            }
        }

        ClassifyViewMethods(program);
        InferTypes(program);
        return program;
    }

    public NativeComposeRecord? FindRecord(IEnumerable<string> keys)
    {
        var list = keys.ToList();
        var sig = Signature(list);
        var exact = Records.FirstOrDefault(r => Signature(r.Fields.Select(f => f.Name)) == sig);
        if (exact is not null) return exact;
        return Records
            .Where(r => list.All(k => r.Fields.Any(f => f.Name == k)))
            .OrderBy(r => r.Fields.Count)
            .FirstOrDefault();
    }

    public string? RecordTypeForKeys(IEnumerable<string> keys)
        => FindRecord(keys)?.Name;

    public string FieldType(string field)
        => FieldTypes.TryGetValue(field, out var t) ? t : "String";

    public static string Signature(IEnumerable<string> keys)
        => string.Join(",", keys.OrderBy(k => k, StringComparer.Ordinal));

    public static bool TryParse(MethodNode method, out StxBody body)
    {
        body = null!;
        var source = method.BodySource ?? "";
        if (!StSyntax.TryParseBody(source, out var parsed, out _) || parsed is null)
            return false;
        body = parsed;
        return true;
    }

    public static string HelperKey(string className, bool classSide, string selector)
        => (classSide ? className + " class>>" : className + ">>") + selector;

    public static string KotlinMethodName(string className, MethodNode method)
    {
        if (method.Selector is "view:dispatch:" or "render:")
            return className + "Screen";
        if (method.Selector == "init")
            return "initial" + className + "State";
        if (method.Selector == "update:model:")
            return "update" + className;
        var head = method.Selector.Split(':')[0];
        var pascalHead = char.ToUpperInvariant(head[0]) + head[1..];
        var prefix = char.ToLowerInvariant(className[0]) + className[1..];
        return prefix + pascalHead;
    }

    private static bool IsViewMethod(MethodNode method, StxBody body)
    {
        if (method.Selector is "view:dispatch:" or "render:")
            return true;
        if (ContainsWidget(body) || ContainsViewCall(body))
            return true;
        return false;
    }

    private static void ClassifyViewMethods(NativeComposeProgram program)
    {
        var methods = program.Apps.SelectMany(a => a.Methods).Concat(program.Helpers.Values).ToList();
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var method in methods)
            {
                if (method.IsView) continue;
                if (!CallsKnownView(method, methods)) continue;
                method.IsView = true;
                changed = true;
            }
        }
    }

    private static bool CallsKnownView(NativeComposeMethod method, List<NativeComposeMethod> methods)
    {
        var found = false;
        void Visit(StxNode? node)
        {
            if (node is null || found) return;
            switch (node)
            {
                case StxSend send:
                    if (send.Receiver is StxVariable { Name: "self" or "super" }
                        && methods.Any(m => m.IsView && m.Node.ClassName == method.Node.ClassName && m.Node.Selector == send.Selector))
                    {
                        found = true;
                        return;
                    }
                    Visit(send.Receiver);
                    foreach (var a in send.Arguments) Visit(a);
                    return;
                case StxCascade cascade:
                    Visit(cascade.Receiver);
                    foreach (var m in cascade.Messages)
                        foreach (var a in m.Arguments) Visit(a);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s);
                    return;
                case StxAssign assign:
                    Visit(assign.Value);
                    return;
                case StxReturn ret:
                    Visit(ret.Value);
                    return;
                case StxDictionary dict:
                    foreach (var i in dict.Items) Visit(i);
                    return;
                case StxBraceArray brace:
                    foreach (var i in brace.Items) Visit(i);
                    return;
                case StxLiteralArray arr:
                    foreach (var i in arr.Elements) Visit(i);
                    return;
            }
        }
        foreach (var s in method.Body.Statements) Visit(s);
        return found;
    }

    private static bool ContainsViewCall(StxBody body)
    {
        var found = false;
        void Visit(StxNode? node)
        {
            if (node is null || found) return;
            switch (node)
            {
                case StxSend send:
                    if (send.Selector is "view:dispatch:" or "applyToScroll:model:"
                        || (send.Selector.Contains("dispatch:", StringComparison.Ordinal)
                            && send.Receiver is StxVariable { Name: "self" or "super" }))
                    {
                        found = true;
                        return;
                    }
                    Visit(send.Receiver);
                    foreach (var a in send.Arguments) Visit(a);
                    return;
                case StxCascade cascade:
                    Visit(cascade.Receiver);
                    foreach (var m in cascade.Messages)
                        foreach (var a in m.Arguments) Visit(a);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s);
                    return;
                case StxAssign assign:
                    Visit(assign.Value);
                    return;
                case StxReturn ret:
                    Visit(ret.Value);
                    return;
                case StxDictionary dict:
                    foreach (var i in dict.Items) Visit(i);
                    return;
                case StxBraceArray brace:
                    foreach (var i in brace.Items) Visit(i);
                    return;
                case StxLiteralArray arr:
                    foreach (var i in arr.Elements) Visit(i);
                    return;
            }
        }
        foreach (var s in body.Statements) Visit(s);
        return found;
    }

    private static bool ContainsWidget(StxBody body)
    {
        var found = false;
        void Visit(StxNode? node)
        {
            if (node is null || found) return;
            switch (node)
            {
                case StxSend { Selector: "new", Receiver: StxVariable v } when BuiltInClassCatalog.IsWidgetClass(v.Name):
                    found = true;
                    return;
                case StxSend send:
                    Visit(send.Receiver);
                    foreach (var a in send.Arguments) Visit(a);
                    return;
                case StxCascade cascade:
                    Visit(cascade.Receiver);
                    foreach (var m in cascade.Messages)
                        foreach (var a in m.Arguments) Visit(a);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s);
                    return;
                case StxAssign assign:
                    Visit(assign.Value);
                    return;
                case StxReturn ret:
                    Visit(ret.Value);
                    return;
                case StxDictionary dict:
                    foreach (var i in dict.Items) Visit(i);
                    return;
                case StxBraceArray brace:
                    foreach (var i in brace.Items) Visit(i);
                    return;
                case StxLiteralArray arr:
                    foreach (var i in arr.Elements) Visit(i);
                    return;
            }
        }
        foreach (var s in body.Statements) Visit(s);
        return found;
    }

    private static void InferTypes(NativeComposeProgram program)
    {
        var recordShapes = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var fieldShapes = new Dictionary<string, string>(StringComparer.Ordinal);

        void ConsiderDict(StxDictionary dict, string? hint)
        {
            var keys = new List<string>();
            var types = new Dictionary<string, string>(StringComparer.Ordinal);
            var allBlocks = dict.Items.Count > 0;
            foreach (var item in dict.Items)
            {
                if (!AppIrTalkDslCodec.IsAssociation(item, out var key, out var value)) continue;
                keys.Add(key);
                types[key] = InferExprType(value, fieldShapes, recordShapes);
                if (value is not StxBlock) allBlocks = false;
            }
            if (keys.Count == 0) return;
            if (allBlocks || keys.Contains("_") || keys.Contains("type"))
                return;
            if (keys.Contains("isDarkTheme") || keys.Contains("stack") || keys.Contains("searchText"))
                return;
            var sig = Signature(keys);
            if (!recordShapes.TryGetValue(sig, out var existing))
            {
                recordShapes[sig] = types;
            }
            else
            {
                foreach (var (k, t) in types)
                    existing[k] = MergeType(existing.GetValueOrDefault(k), t);
            }
            if (hint is not null)
                fieldShapes[hint] = "List<" + sig + ">";
        }

        void Walk(StxNode? node, string? listHint)
        {
            switch (node)
            {
                case StxDictionary dict:
                    ConsiderDict(dict, null);
                    foreach (var item in dict.Items)
                    {
                        if (AppIrTalkDslCodec.IsAssociation(item, out var assocKey, out var assocValue))
                            Walk(assocValue, assocKey);
                        else
                            Walk(item, listHint);
                    }
                    return;
                case StxLiteralArray arr:
                    foreach (var el in arr.Elements)
                    {
                        if (el is StxDictionary d) ConsiderDict(d, listHint);
                        Walk(el, listHint);
                    }
                    return;
                case StxBraceArray brace:
                    foreach (var el in brace.Items)
                    {
                        if (el is StxDictionary d) ConsiderDict(d, listHint);
                        Walk(el, listHint);
                    }
                    return;
                case StxSend send:
                    Walk(send.Receiver, listHint);
                    foreach (var a in send.Arguments) Walk(a, listHint);
                    if (send.Selector == "putImmutable:" && send.Arguments.Count == 2
                        && send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } key)
                        Walk(send.Arguments[1], key.Text);
                    return;
                case StxCascade cascade:
                    Walk(cascade.Receiver, listHint);
                    foreach (var m in cascade.Messages)
                        foreach (var a in m.Arguments) Walk(a, listHint);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Walk(s, listHint);
                    return;
                case StxAssign assign:
                    Walk(assign.Value, listHint);
                    return;
                case StxReturn ret:
                    Walk(ret.Value, listHint);
                    return;
            }
        }

        foreach (var app in program.Apps)
        {
            foreach (var method in app.Methods)
                foreach (var stmt in method.Body.Statements)
                    Walk(stmt, null);
        }
        foreach (var helper in program.Helpers.Values)
            foreach (var stmt in helper.Body.Statements)
                Walk(stmt, null);

        MergePersonShapes(recordShapes, fieldShapes);

        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (sig, fields) in recordShapes.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var name = RecordNameFor(sig, fieldShapes, usedNames);
            var record = new NativeComposeRecord { Name = name };
            foreach (var key in sig.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kt = fields.GetValueOrDefault(key) ?? "String";
                if (kt.StartsWith("List<", StringComparison.Ordinal) && kt.EndsWith('>'))
                {
                    var inner = kt[5..^1];
                    if (recordShapes.ContainsKey(inner))
                    {
                        // filled after names assigned
                    }
                }
                record.Fields.Add(new NativeComposeField
                {
                    Name = key,
                    KotlinType = kt,
                    DefaultKotlin = DefaultFor(kt)
                });
            }
            program.Records.Add(record);
            program.RecordByKeySet[sig] = name;
        }

        foreach (var record in program.Records)
        {
            foreach (var field in record.Fields)
                field.KotlinType = ResolveType(field.KotlinType, program);
            foreach (var field in record.Fields)
            {
                if (field.Name == "demos" && field.KotlinType == "String"
                    && program.Records.Any(r => r.Name == "DemoItem"))
                    field.KotlinType = "List<DemoItem>";
                field.DefaultKotlin = DefaultFor(field.KotlinType);
            }
        }

        foreach (var app in program.Apps)
        {
            var initExpr = RootExpr(app.Init!.Body);
            if (initExpr is StxDictionary dict)
            {
                foreach (var item in dict.Items)
                {
                    if (!AppIrTalkDslCodec.IsAssociation(item, out var key, out var value)) continue;
                    var kt = InferFieldType(key, value, program, fieldShapes);
                    app.Fields.Add(new NativeComposeField
                    {
                        Name = key,
                        KotlinType = kt,
                        DefaultKotlin = DefaultFor(kt),
                        Initial = value
                    });
                    if (app.ClassName == program.EntryClass)
                        program.FieldTypes[key] = kt;
                }
            }
            else
            {
                // Non-literal init: fall back to Standalone field names as strings.
                var shape = StandaloneMvuAnalyzer.Analyze(app.ClassName, app.Methods.Select(m => m.Node));
                if (shape is not null)
                {
                    foreach (var f in shape.Fields)
                    {
                        app.Fields.Add(new NativeComposeField
                        {
                            Name = f.Name,
                            KotlinType = "String",
                            DefaultKotlin = "\"\""
                        });
                        if (app.ClassName == program.EntryClass)
                            program.FieldTypes[f.Name] = "String";
                    }
                }
            }
        }

        // Nested page apps share the shell dictionary. Ensure the entry model has every
        // field a page view or update reads.
        var entryApp = program.Entry;
        foreach (var app in program.Apps)
        {
            foreach (var field in app.Fields)
            {
                if (entryApp.Fields.Any(f => f.Name == field.Name)) continue;
                entryApp.Fields.Add(new NativeComposeField
                {
                    Name = field.Name,
                    KotlinType = field.KotlinType,
                    DefaultKotlin = field.DefaultKotlin,
                    Initial = field.Initial
                });
                program.FieldTypes[field.Name] = field.KotlinType;
            }
        }

        foreach (var field in entryApp.Fields)
            program.FieldTypes[field.Name] = field.KotlinType;
    }

    private static void MergePersonShapes(
        Dictionary<string, Dictionary<string, string>> recordShapes,
        Dictionary<string, string> fieldShapes)
    {
        var personSigs = recordShapes.Keys
            .Where(sig =>
            {
                var keys = sig.Split(',', StringSplitOptions.RemoveEmptyEntries);
                return keys.Contains("name") && (keys.Contains("age") || keys.Contains("location") || keys.Contains("dateOfBirth"));
            })
            .ToList();
        if (personSigs.Count <= 1) return;
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var sig in personSigs)
        {
            foreach (var (k, t) in recordShapes[sig])
                merged[k] = MergeType(merged.GetValueOrDefault(k), t);
            recordShapes.Remove(sig);
        }
        var mergedSig = Signature(merged.Keys);
        recordShapes[mergedSig] = merged;
        foreach (var key in fieldShapes.Keys.ToList())
        {
            var type = fieldShapes[key];
            if (type.StartsWith("List<", StringComparison.Ordinal) && personSigs.Contains(type[5..^1]))
                fieldShapes[key] = "List<" + mergedSig + ">";
        }
    }

    private static string RecordNameFor(string sig, Dictionary<string, string> fieldShapes, HashSet<string> used)
    {
        foreach (var (field, type) in fieldShapes)
        {
            if (type == "List<" + sig + ">")
            {
                var candidate = Singular(Pascal(field));
                if (candidate.EndsWith("Catalog", StringComparison.Ordinal))
                    candidate = candidate[..^"Catalog".Length] + "Group";
                if (candidate is "FilterOption" or "DemoGroup" or "Demo" or "Person" or "Item")
                {
                    if (candidate == "Demo") candidate = "DemoItem";
                    if (candidate == "Item") candidate = "Person";
                    if (!used.Contains(candidate)) return candidate;
                }
                if (!used.Contains(candidate)) return candidate;
            }
        }
        var keys = sig.Split(',');
        if (keys.Contains("glyph") && keys.Contains("page")) return Unique("DemoItem", used);
        if (keys.Contains("demos") && keys.Contains("accent")) return Unique("DemoGroup", used);
        if (keys.Contains("name") && (keys.Contains("age") || keys.Contains("location") || keys.Contains("dateOfBirth")))
            return used.Contains("Person") ? "Person" : Unique("Person", used);
        if (keys.SequenceEqual(new[] { "name" })) return Unique("FilterOption", used);
        return Unique("Record" + Math.Abs(sig.GetHashCode(StringComparison.Ordinal)).ToString("X"), used);
    }

    private static string Unique(string name, HashSet<string> used)
    {
        if (used.Add(name)) return name;
        var i = 2;
        while (!used.Add(name + i)) i++;
        return name + i;
    }

    private static string Singular(string name)
    {
        if (name.EndsWith("ies", StringComparison.Ordinal)) return name[..^3] + "y";
        if (name.EndsWith("s", StringComparison.Ordinal) && name.Length > 1) return name[..^1];
        return name;
    }

    private static string Pascal(string name)
        => string.IsNullOrEmpty(name) ? name : char.ToUpperInvariant(name[0]) + name[1..];

    private static string InferFieldType(
        string key,
        StxNode value,
        NativeComposeProgram program,
        Dictionary<string, string> fieldShapes)
    {
        if (key == "stack") return "List<String>";
        var inferred = InferExprType(value, fieldShapes, new Dictionary<string, Dictionary<string, string>>());
        return ResolveType(inferred, program, key);
    }

    private static string ResolveType(string type, NativeComposeProgram program, string? fieldHint = null)
    {
        if (type.StartsWith("List<", StringComparison.Ordinal) && type.EndsWith('>'))
        {
            var inner = type[5..^1];
            if (program.RecordByKeySet.TryGetValue(inner, out var rec))
                return "List<" + rec + ">";
            if (inner.Contains(','))
            {
                var recByKeys = program.FindRecord(inner.Split(',', StringSplitOptions.RemoveEmptyEntries));
                if (recByKeys is not null)
                    return "List<" + recByKeys.Name + ">";
                return "List<String>";
            }
            return type;
        }
        if (program.RecordByKeySet.TryGetValue(type, out var record))
            return record;
        return type;
    }

    private static string InferExprType(
        StxNode node,
        Dictionary<string, string> fieldShapes,
        Dictionary<string, Dictionary<string, string>> records)
    {
        switch (node)
        {
            case StxLiteral lit:
                return lit.Kind switch
                {
                    StxLiteralKind.True or StxLiteralKind.False => "Boolean",
                    StxLiteralKind.Integer => "Int",
                    StxLiteralKind.Float => "Double",
                    StxLiteralKind.Nil => "String",
                    _ => "String"
                };
            case StxLiteralArray arr:
                if (arr.Elements.Count == 0) return "List<String>";
                if (arr.Elements.All(e => e is StxDictionary))
                {
                    var keys = KeysOf((StxDictionary)arr.Elements[0]);
                    return "List<" + Signature(keys) + ">";
                }
                if (arr.Elements.All(e => e is StxLiteral { Kind: StxLiteralKind.Symbol or StxLiteralKind.String }))
                    return "List<String>";
                return "List<String>";
            case StxBraceArray brace:
                if (brace.Items.Count == 0) return "List<String>";
                if (brace.Items.All(e => e is StxDictionary))
                    return "List<" + Signature(KeysOf((StxDictionary)brace.Items[0])) + ">";
                return "List<String>";
            case StxDictionary dict:
                return Signature(KeysOf(dict));
            case StxSend send:
                if (send.Selector is "asString" or "asLowercase" or "asUppercase" or "trim")
                    return "String";
                if (send.Selector is "asNumber")
                    return "Double";
                if (send.Selector is "size")
                    return "Int";
                if (send.Selector is "addImmutable:" or "removeAtImmutable:")
                    return InferExprType(send.Receiver, fieldShapes, records);
                if (send.Selector is "==" or "=" or ">" or "<" or ">=" or "<=" or "&" or "|" or "and:" or "or:" or "not")
                    return "Boolean";
                if (send.Selector == "at:" && send.Receiver is StxSend { Selector: "init" })
                    return "Boolean";
                if (send.Selector == "ifTrue:ifFalse:" && send.Arguments.Count == 2)
                    return InferExprType(BlockValue(send.Arguments[0]) ?? send.Arguments[0], fieldShapes, records);
                if (send.Selector == "at:" && send.Arguments.Count == 1
                    && send.Arguments[0] is StxLiteral { Kind: StxLiteralKind.Symbol } key)
                {
                    if (fieldShapes.TryGetValue(key.Text, out var hinted))
                        return ResolveHint(hinted);
                    if (key.Text is "stack") return "List<String>";
                    if (key.Text is "groups" or "demoCatalog") return "List<demoCatalog,name,accent,count,demos>";
                    return "String";
                }
                return InferExprType(send.Receiver, fieldShapes, records);
            default:
                return "String";
        }
    }

    private static string ResolveHint(string hinted)
    {
        if (hinted.StartsWith("List<", StringComparison.Ordinal)) return hinted;
        return hinted;
    }

    private static StxNode? BlockValue(StxNode node)
    {
        if (node is StxBlock { Statements.Count: 1 } block)
            return block.Statements[0] is StxReturn r ? r.Value : block.Statements[0];
        return null;
    }

    private static List<string> KeysOf(StxDictionary dict)
    {
        var keys = new List<string>();
        foreach (var item in dict.Items)
        {
            if (AppIrTalkDslCodec.IsAssociation(item, out var key, out _))
                keys.Add(key);
        }
        return keys;
    }

    private static string MergeType(string? a, string b)
    {
        if (string.IsNullOrEmpty(a) || a == b) return b;
        if (a == "Int" && b == "Double" || a == "Double" && b == "Int") return "Double";
        if (a.StartsWith("List<", StringComparison.Ordinal) && b.StartsWith("List<", StringComparison.Ordinal))
        {
            var ia = a[5..^1];
            var ib = b[5..^1];
            if (ia == ib) return a;
            if (ia.Contains(',') && ib.Contains(','))
            {
                var merged = Signature(ia.Split(',').Concat(ib.Split(',')).Distinct());
                return "List<" + merged + ">";
            }
        }
        if (a.Contains(',') && b.Contains(','))
            return Signature(a.Split(',').Concat(b.Split(',')).Distinct());
        return "String";
    }

    public static string DefaultFor(string kotlinType) => kotlinType switch
    {
        "Boolean" => "false",
        "Int" => "0",
        "Double" => "0.0",
        "String" => "\"\"",
        _ when kotlinType.StartsWith("List<", StringComparison.Ordinal) => "emptyList()",
        _ => kotlinType + "()"
    };

    private static List<StandaloneMvuAnalyzer.MsgShape> CollectMessages(IEnumerable<MethodNode> methods)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var payloads = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var method in methods)
        {
            var body = method.BodySource ?? "";
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)"))
                names.Add(m.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, @"dispatch\s+value:\s*#([A-Za-z_][A-Za-z0-9_]*)"))
                names.Add(m.Groups[1].Value);
            foreach (System.Text.RegularExpressions.Match dict in System.Text.RegularExpressions.Regex.Matches(body, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)[\s\S]*?#\}"))
            {
                var msgName = dict.Groups[1].Value;
                foreach (System.Text.RegularExpressions.Match key in System.Text.RegularExpressions.Regex.Matches(dict.Value, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->"))
                {
                    var field = key.Groups[1].Value;
                    if (field is "type") continue;
                    if (!payloads.TryGetValue(msgName, out var set))
                        payloads[msgName] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(field);
                }
            }
        }
        names.Remove("_");
        names.Remove("main");
        names.Remove("withDataTemplate");
        names.Remove("withDataTemplatePageFromType");
        names.Remove("withDataTemplateSelector");
        names.Remove("withoutDataTemplate");
        foreach (var method in methods.Where(m => m.Selector is "update:model:"))
        {
            if (!TryParse(method, out var parsed)) continue;
            CollectUpdateMatchNames(parsed, names);
            CollectUpdatePayloads(parsed, payloads);
        }
        foreach (var method in methods)
        {
            var body = method.BodySource ?? "";
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                         body, @"#type\s*->\s*#([A-Za-z_][A-Za-z0-9_]*)"))
            {
                var msgName = m.Groups[1].Value;
                var slice = body.Substring(m.Index, Math.Min(240, body.Length - m.Index));
                foreach (System.Text.RegularExpressions.Match key in System.Text.RegularExpressions.Regex.Matches(slice, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->"))
                {
                    var field = key.Groups[1].Value;
                    if (field is "type") continue;
                    if (!payloads.TryGetValue(msgName, out var set))
                        payloads[msgName] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(field);
                }
            }
        }
        return names.OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => new StandaloneMvuAnalyzer.MsgShape(
                n,
                payloads.TryGetValue(n, out var p) ? p.OrderBy(x => x, StringComparer.Ordinal).ToList() : Array.Empty<string>()))
            .ToList();
    }

    private static void CollectUpdatePayloads(StxBody body, Dictionary<string, HashSet<string>> payloads)
    {
        void VisitMatch(StxNode? node)
        {
            if (node is StxSend { Selector: "match:", Receiver: StxVariable v, Arguments: [StxDictionary cases] }
                && v.Name is "msg" or "msgType" or "rawType")
            {
                foreach (var item in cases.Items)
                {
                    if (!AppIrTalkDslCodec.IsAssociation(item, out var key, out var value) || key == "_") continue;
                    var fields = new HashSet<string>(StringComparer.Ordinal);
                    CollectMsgFields(value, fields);
                    if (fields.Count == 0) continue;
                    if (!payloads.TryGetValue(key, out var set))
                        payloads[key] = set = fields;
                    else
                        foreach (var f in fields) set.Add(f);
                }
            }
            switch (node)
            {
                case StxSend send:
                    VisitMatch(send.Receiver);
                    foreach (var a in send.Arguments) VisitMatch(a);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) VisitMatch(s);
                    return;
                case StxAssign assign:
                    VisitMatch(assign.Value);
                    return;
                case StxReturn ret:
                    VisitMatch(ret.Value);
                    return;
            }
        }
        foreach (var s in body.Statements) VisitMatch(s);
    }

    private static void CollectMsgFields(StxNode? node, HashSet<string> fields)
    {
        switch (node)
        {
            case StxSend { Selector: "at:", Receiver: StxVariable { Name: "msg" }, Arguments: [StxLiteral { Kind: StxLiteralKind.Symbol } key] }:
                if (key.Text != "type") fields.Add(key.Text);
                return;
            case StxSend send:
                CollectMsgFields(send.Receiver, fields);
                foreach (var a in send.Arguments) CollectMsgFields(a, fields);
                return;
            case StxBlock block:
                foreach (var s in block.Statements) CollectMsgFields(s, fields);
                return;
            case StxAssign assign:
                CollectMsgFields(assign.Value, fields);
                return;
            case StxReturn ret:
                CollectMsgFields(ret.Value, fields);
                return;
            case StxDictionary dict:
                foreach (var i in dict.Items) CollectMsgFields(i, fields);
                return;
        }
    }

    private static void CollectUpdateMatchNames(StxBody body, HashSet<string> names)
    {
        void Visit(StxNode? node, bool inMsgMatch)
        {
            switch (node)
            {
                case StxSend { Selector: "match:", Arguments: [StxDictionary cases] } send:
                    var msgMatch = send.Receiver is StxVariable v && v.Name is "msg" or "msgType" or "rawType";
                    if (msgMatch)
                    {
                        foreach (var item in cases.Items)
                        {
                            if (AppIrTalkDslCodec.IsAssociation(item, out var key, out var value) && key != "_")
                                names.Add(key);
                            Visit(item, true);
                        }
                    }
                    else
                    {
                        Visit(send.Receiver, inMsgMatch);
                        foreach (var a in send.Arguments) Visit(a, false);
                    }
                    return;
                case StxSend send:
                    if (send.Selector is "==" or "="
                        && send.Receiver is StxVariable mv && mv.Name is "msg" or "msgType" or "rawType"
                        && send.Arguments is [StxLiteral { Kind: StxLiteralKind.Symbol } msgSym])
                        names.Add(msgSym.Text);
                    Visit(send.Receiver, inMsgMatch);
                    foreach (var a in send.Arguments) Visit(a, inMsgMatch);
                    return;
                case StxBlock block:
                    foreach (var s in block.Statements) Visit(s, inMsgMatch);
                    return;
                case StxAssign assign:
                    Visit(assign.Value, inMsgMatch);
                    return;
                case StxReturn ret:
                    Visit(ret.Value, inMsgMatch);
                    return;
                case StxDictionary dict:
                    foreach (var i in dict.Items) Visit(i, inMsgMatch);
                    return;
            }
        }
        foreach (var s in body.Statements) Visit(s, false);
    }

    public static StxNode? RootExpr(StxBody body)
    {
        if (body.Statements.Count == 0) return null;
        var last = body.Statements[^1];
        return last is StxReturn r ? r.Value : last;
    }
}
