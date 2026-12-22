using St2Native.Core.AppIrBridge;
using St2Native.Core.Ast;
using St2Native.Core.Parsing;

namespace St2Native.Core.Workspace;

/// <summary>A <c>name:</c> message sent to a widget whose class (and superclasses) do not define it.</summary>
public sealed record MissingWidgetProperty(
    string Selector,
    string ReceiverClass,
    IReadOnlyList<string> Hierarchy,
    string? DidYouMean,
    IReadOnlyList<string> ReadByHosts);

/// <summary>
/// Finds property-like messages in a method body that no class in the receiver's hierarchy
/// understands, so Studio can offer to define them. Receiver classes are inferred for
/// <c>Widget new</c>, cascades, <c>yourself</c>, assignments to temporaries, and helper methods
/// whose body returns a widget. Anything else is left alone.
/// </summary>
public static class MissingWidgetProperties
{
    public static IReadOnlyList<MissingWidgetProperty> Find(
        string methodSource,
        IReadOnlyList<ClassNode> classes,
        IReadOnlyList<MethodNode> methods,
        string? repoRoot)
    {
        var parser = new SmalltalkParser();
        List<MethodNode> parsed;
        try
        {
            (_, parsed) = parser.ParseSource(methodSource, "", TargetPlatform.Shared, "");
        }
        catch
        {
            return Array.Empty<MissingWidgetProperty>();
        }
        if (parsed.Count != 1)
            return Array.Empty<MissingWidgetProperty>();

        var model = new ClassModel(classes, methods);
        var method = parsed[0];
        if (!StSyntax.TryParseBody(method.BodySource, out var body, out _) || body is null)
            return Array.Empty<MissingWidgetProperty>();

        var found = new Dictionary<string, MissingWidgetProperty>(StringComparer.Ordinal);
        var walker = new Walker(model, method, found, repoRoot);
        walker.WalkStatements(body!.Statements, new Dictionary<string, string>(StringComparer.Ordinal));
        return found.Values.ToList();
    }

    /// <summary>Class of the widget a method returns, when its body ends in a single widget expression.</summary>
    public static string? ReturnClass(MethodNode method, ClassModel model)
    {
        if (!StSyntax.TryParseBody(method.BodySource, out var body, out _) || body is null || body.Statements.Count == 0)
            return null;
        var last = body.Statements[^1];
        var expr = last is StxReturn ret ? ret.Value : last;
        // Parameters carry no class; leave them unknown.
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        return new Walker(model, method, null, null).ClassOf(expr, env);
    }

    public sealed class ClassModel
    {
        private readonly Dictionary<string, string?> _supers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _selectors = new(StringComparer.Ordinal);
        private readonly List<MethodNode> _methods;

        public ClassModel(IReadOnlyList<ClassNode> classes, IReadOnlyList<MethodNode> methods)
        {
            _methods = methods.ToList();
            foreach (var spec in BuiltInClassCatalog.All)
            {
                _supers[spec.Name] = spec.SuperclassName;
                _selectors[spec.Name] = spec.Methods.Where(m => !m.IsClassSide).Select(m => m.Selector).ToHashSet(StringComparer.Ordinal);
            }
            foreach (var cls in classes)
            {
                _supers[cls.Name] = cls.SuperclassName;
                if (!_selectors.ContainsKey(cls.Name))
                    _selectors[cls.Name] = new HashSet<string>(StringComparer.Ordinal);
            }
            foreach (var m in methods.Where(m => !m.IsClassSide))
            {
                if (!_selectors.TryGetValue(m.ClassName, out var set))
                    _selectors[m.ClassName] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(m.Selector);
            }
        }

        public bool IsKnown(string name) => _supers.ContainsKey(name);

        public bool IsWidget(string name)
        {
            foreach (var c in Chain(name))
            {
                if (c == "View" || BuiltInClassCatalog.IsWidgetClass(c))
                    return true;
            }
            return false;
        }

        /// <summary>The class and its superclasses, most specific first, stopping before SmalltalkObject.</summary>
        public IReadOnlyList<string> Chain(string name)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string? current = name;
            while (!string.IsNullOrEmpty(current) && current != "SmalltalkObject" && seen.Add(current))
            {
                list.Add(current);
                current = _supers.TryGetValue(current, out var s) ? s : null;
            }
            return list;
        }

        public bool Understands(string className, string selector)
        {
            foreach (var c in Chain(className))
            {
                if (_selectors.TryGetValue(c, out var set) && set.Contains(selector))
                    return true;
                if (c == "View" && selector is "yourself" or "add:")
                    return true;
            }
            return selector is "yourself" or "new";
        }

        public IEnumerable<string> KnownSelectors(string className)
            => Chain(className).SelectMany(c => _selectors.TryGetValue(c, out var set) ? set : Enumerable.Empty<string>()).Distinct();

        public MethodNode? FindInstanceMethod(string className, string selector)
        {
            foreach (var c in Chain(className))
            {
                var m = _methods.FirstOrDefault(x => !x.IsClassSide && x.ClassName == c && x.Selector == selector);
                if (m is not null)
                    return m;
            }
            return null;
        }
    }

    private sealed class Walker
    {
        private readonly ClassModel _model;
        private readonly MethodNode _method;
        private readonly Dictionary<string, MissingWidgetProperty>? _found;
        private readonly string? _repoRoot;

        public Walker(ClassModel model, MethodNode method, Dictionary<string, MissingWidgetProperty>? found, string? repoRoot)
        {
            _model = model;
            _method = method;
            _found = found;
            _repoRoot = repoRoot;
        }

        public void WalkStatements(IReadOnlyList<StxNode> statements, Dictionary<string, string> env)
        {
            foreach (var s in statements)
                ClassOf(s, env);
        }

        /// <summary>Walk <paramref name="node"/> and return the widget class it evaluates to, if known.</summary>
        public string? ClassOf(StxNode node, Dictionary<string, string> env)
        {
            switch (node)
            {
                case StxVariable v:
                    return env.TryGetValue(v.Name, out var c) ? c : null;

                case StxAssign a:
                {
                    var cls = ClassOf(a.Value, env);
                    if (cls is not null) env[a.Name] = cls; else env.Remove(a.Name);
                    return cls;
                }

                case StxReturn r:
                    return ClassOf(r.Value, env);

                case StxBlock b:
                {
                    var inner = new Dictionary<string, string>(env, StringComparer.Ordinal);
                    WalkStatements(b.Statements, inner);
                    return null;
                }

                case StxCascade cascade:
                {
                    var cls = ClassOf(cascade.Receiver, env);
                    foreach (var msg in cascade.Messages)
                    {
                        foreach (var arg in msg.Arguments)
                            ClassOf(arg, env);
                        Check(cls, msg.Selector);
                    }
                    return cls;
                }

                case StxSend send:
                {
                    string? recvClass;
                    if (send.Receiver is StxVariable clsVar && send.Selector == "new" && _model.IsKnown(clsVar.Name))
                    {
                        return _model.IsWidget(clsVar.Name) ? clsVar.Name : null;
                    }
                    else
                    {
                        recvClass = ClassOf(send.Receiver, env);
                    }
                    foreach (var arg in send.Arguments)
                        ClassOf(arg, env);

                    if (send.Receiver is StxVariable self && self.Name == "self" && send.Selector != "new")
                    {
                        // Helper on the app class: its result class comes from the helper's body.
                        var helper = _model.FindInstanceMethod(_method.ClassName, send.Selector);
                        if (helper is not null)
                            return ReturnClass(helper, _model);
                        return null;
                    }

                    if (recvClass is null)
                        return null;
                    if (send.Selector == "yourself")
                        return recvClass;
                    Check(recvClass, send.Selector);
                    // Property setters and add: answer the receiver; other messages have unknown results.
                    if (send.Selector == "add:" || (send.Selector.EndsWith(':') && send.Selector.Count(ch => ch == ':') == 1
                        && (_model.Understands(recvClass, send.Selector) ? IsPropSetter(recvClass, send.Selector) : true)))
                        return recvClass;
                    return null;
                }

                default:
                    return null;
            }
        }

        private bool IsPropSetter(string className, string selector)
        {
            if (BuiltInClassCatalog.IsWidgetProp(selector) || WidgetPropertyMethods.IsProp(selector))
                return true;
            var m = _model.FindInstanceMethod(className, selector);
            return m is not null && (m.BodySource ?? "").Contains(WidgetPropertyMethods.PropPrimitive, StringComparison.Ordinal);
        }

        private void Check(string? receiverClass, string selector)
        {
            if (_found is null || receiverClass is null)
                return;
            if (!selector.EndsWith(':') || selector.Count(ch => ch == ':') != 1)
                return;
            if (_model.Understands(receiverClass, selector))
                return;
            if (_found.ContainsKey(selector + "@" + receiverClass))
                return;

            var suggestion = Closest(_model.KnownSelectors(receiverClass).Where(s => s.EndsWith(':')), selector);
            var hosts = Array.Empty<string>() as IReadOnlyList<string>;
            if (_repoRoot is not null)
            {
                var report = PrimitiveImplementationBrowser.FindWidgetPropertyUsages(_repoRoot, selector);
                hosts = report.Sites.Select(s => s.Host).Distinct().ToList();
            }
            _found[selector + "@" + receiverClass] = new MissingWidgetProperty(
                selector, receiverClass, _model.Chain(receiverClass), suggestion, hosts);
        }

        private static string? Closest(IEnumerable<string> candidates, string selector)
        {
            string? best = null;
            var bestDistance = 3;
            foreach (var c in candidates)
            {
                var d = Distance(c, selector);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            return best;
        }

        private static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (var j = 0; j <= b.Length; j++) d[0, j] = j;
            for (var i = 1; i <= a.Length; i++)
                for (var j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }
    }
}
