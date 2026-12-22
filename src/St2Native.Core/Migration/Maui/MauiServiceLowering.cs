using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Lowers view-model and code-behind logic that talks to HTTP services into MVU branches:
/// Refit endpoints become <c>Http get:</c> commands, JSON DTOs become <c>parseJson</c> decoders,
/// awaits become follow-up messages, and alerts / browser launches become model or <c>Cmd</c> effects.
/// Anything outside the supported subset is reported as a gap with the original C#.
/// </summary>
public sealed class MauiServiceLowering
{
    public const string LoweredRefreshAttribute = "ssLoweredRefresh";

    sealed record Endpoint(string Name, string UrlTemplate, IReadOnlyList<string> Params, string? ItemType, bool IsList);

    sealed class NotLowerable(string reason, SyntaxNode node) : Exception(reason)
    {
        public SyntaxNode Node { get; } = node;
    }

    readonly MauiProjectInfo _project;
    readonly Dictionary<string, List<ClassDeclarationSyntax>> _classes = new(StringComparer.Ordinal);
    readonly Dictionary<string, Endpoint> _endpoints = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _relPaths = new();

    MauiViewModelInfo _vm = null!;
    ClassDeclarationSyntax? _vmClass;
    ClassDeclarationSyntax? _pageClass;
    readonly HashSet<string> _helpersAdded = new(StringComparer.Ordinal);
    readonly List<string> _gaps = new();

    MauiServiceLowering(MauiProjectInfo project, IEnumerable<string> csFiles)
    {
        _project = project;
        foreach (var file in csFiles)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: file);
            foreach (var cls in tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (!_classes.TryGetValue(cls.Identifier.Text, out var list))
                    _classes[cls.Identifier.Text] = list = new();
                list.Add(cls);
                _relPaths[cls.Identifier.Text] = Path.GetRelativePath(project.RootDirectory, file);
            }
            CollectRefitEndpoints(tree.GetRoot());
        }
        CollectServiceWrappers();
    }

    public static void Apply(MauiProjectInfo project, IEnumerable<string> csFiles)
    {
        var lowering = new MauiServiceLowering(project, csFiles);
        foreach (var page in project.Pages)
            if (page.ViewModel is not null)
                lowering.LowerPage(page);
        if (lowering._usedEndpoint)
            MarkPackageHandled(project, "Refit", "Refit endpoints were lowered to Http get: commands.");
        if (lowering._loweredCommand)
            MarkPackageHandled(project, "AsyncAwaitBestPractices", "Async commands and weak events were lowered to MVU messages.");
    }

    bool _usedEndpoint;
    bool _loweredCommand;

    /// <summary>Turns the generic "NuGet package is not migrated" gap into Info once its usage was translated.</summary>
    public static void MarkPackageHandled(MauiProjectInfo project, string packagePrefix, string how)
    {
        for (var i = 0; i < project.Diagnostics.Count; i++)
        {
            var d = project.Diagnostics[i];
            if (d.Severity == MauiDiagnosticSeverity.Gap &&
                d.Subject.StartsWith("NuGet:" + packagePrefix, StringComparison.OrdinalIgnoreCase))
                project.Diagnostics[i] = d with { Severity = MauiDiagnosticSeverity.Info, Message = $"NuGet package '{d.Subject[6..]}': {how}", Suggestion = null };
        }
    }

    // ================= endpoints =================

    void CollectRefitEndpoints(SyntaxNode root)
    {
        var baseUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.Text: "For" } g } ma &&
                ma.Expression.ToString().EndsWith("RestService", StringComparison.Ordinal) &&
                inv.ArgumentList.Arguments.FirstOrDefault()?.Expression is { } arg &&
                ConstantString(arg) is { } url)
                baseUrls[g.TypeArgumentList.Arguments[0].ToString()] = url.TrimEnd('/');
        }
        foreach (var (iface, url) in baseUrls)
            _pendingBaseUrls[iface] = url;

        foreach (var iface in root.DescendantNodes().OfType<InterfaceDeclarationSyntax>())
            _interfaces[iface.Identifier.Text] = iface;

        foreach (var (name, iface) in _interfaces)
        {
            if (!_pendingBaseUrls.TryGetValue(name, out var baseUrl))
                continue;
            foreach (var m in iface.Members.OfType<MethodDeclarationSyntax>())
            {
                var get = m.AttributeLists.SelectMany(a => a.Attributes)
                    .FirstOrDefault(a => a.Name.ToString() is "Get" or "GetAttribute" or "Refit.Get");
                var path = get?.ArgumentList?.Arguments.FirstOrDefault()?.Expression is { } p ? ConstantString(p) : null;
                if (path is null)
                    continue;
                var (itemType, isList) = PayloadType(m.ReturnType);
                _endpoints[m.Identifier.Text] = new Endpoint(m.Identifier.Text, baseUrl + path,
                    m.ParameterList.Parameters.Select(x => x.Identifier.Text).ToList(), itemType, isList);
            }
        }
    }

    readonly Dictionary<string, string> _pendingBaseUrls = new(StringComparer.Ordinal);
    readonly Dictionary<string, InterfaceDeclarationSyntax> _interfaces = new(StringComparer.Ordinal);

    /// <summary><c>static Task&lt;StoryModel&gt; GetStory(string id) =&gt; AttemptAndRetry(() =&gt; Client.GetStory(id))</c>.</summary>
    void CollectServiceWrappers()
    {
        foreach (var cls in _classes.Values.SelectMany(c => c))
        {
            foreach (var m in cls.Members.OfType<MethodDeclarationSyntax>())
            {
                var key = cls.Identifier.Text + "." + m.Identifier.Text;
                var inner = m.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Select(i => i.Expression is MemberAccessExpressionSyntax ma ? ma.Name.Identifier.Text : null)
                    .FirstOrDefault(n => n is not null && _endpoints.ContainsKey(n) && n == m.Identifier.Text);
                if (inner is not null)
                    _endpoints[key] = _endpoints[inner];
            }
        }
    }

    static (string? ItemType, bool IsList) PayloadType(TypeSyntax returnType)
    {
        var t = returnType;
        if (t is GenericNameSyntax { Identifier.Text: "Task" or "ValueTask" } task)
            t = task.TypeArgumentList.Arguments[0];
        if (t is GenericNameSyntax g && g.Identifier.Text is "List" or "IList" or "IReadOnlyList" or "IEnumerable" or "ICollection" or "IReadOnlyCollection")
            return (Simple(g.TypeArgumentList.Arguments[0]), true);
        if (t is ArrayTypeSyntax arr)
            return (Simple(arr.ElementType), true);
        return (Simple(t), false);
    }

    Endpoint? ResolveEndpoint(ExpressionSyntax callee)
    {
        var text = callee.ToString();
        var parts = text.Split('.');
        if (parts.Length >= 2 && _endpoints.TryGetValue(parts[^2] + "." + parts[^1], out var wrapped))
            return wrapped;
        return _endpoints.TryGetValue(parts[^1], out var direct) && parts.Length >= 2 ? direct : null;
    }

    string UrlExpr(Endpoint ep, IReadOnlyList<string> argExprs)
    {
        var sb = new StringBuilder();
        var template = ep.UrlTemplate;
        var parts = new List<string>();
        var i = 0;
        while (i < template.Length)
        {
            var open = template.IndexOf('{', i);
            if (open < 0) { parts.Add(Quote(template[i..])); break; }
            if (open > i) parts.Add(Quote(template[i..open]));
            var close = template.IndexOf('}', open);
            var name = template[(open + 1)..close];
            var index = ep.Params.ToList().IndexOf(name);
            parts.Add(index >= 0 && index < argExprs.Count ? $"({argExprs[index]}) asString" : "''");
            i = close + 1;
        }
        return parts.Count == 1 ? parts[0] : "(" + string.Join(" , ", parts) + ")";
    }

    // ================= page =================

    void LowerPage(MauiPageInfo page)
    {
        _vm = page.ViewModel!;
        _vmClass = FindClass(_vm.ClassName);
        _pageClass = page.CodeBehindFilePath is { } cb ? FindClass(page.PageName) : null;
        if (_vmClass is null)
            return;

        // Pull-to-refresh: the RefreshView command, its IsRefreshing key, and an OnAppearing kick-off.
        var refresh = FindRefreshView(page.RootContent);
        string? refreshingKey = refresh is not null && refresh.Bindings.TryGetValue("IsRefreshing", out var rb) ? MauiNaming.ToCamelCase(rb.Path) : null;

        Walk(page.RootContent, n =>
        {
            if (!n.Bindings.TryGetValue("Command", out var b))
                return;
            var name = MauiNaming.NormalizeCommandPath(b.Path);
            if (_vm.Commands.Any(c => c.CommandName == name) || CommandMethod(name) is not { } m)
                return;
            _vm.Commands.Add(new MauiCommandInfo
            {
                CommandName = name,
                MessageSymbol = MauiNaming.CommandToMessageSymbol(name),
                MethodName = m.Identifier.Text,
                IsAsync = m.Modifiers.Any(SyntaxKind.AsyncKeyword),
                SourceFile = Rel(m),
                Line = Line(m)
            });
        });

        foreach (var cmd in _vm.Commands.ToList())
        {
            var placeholder = cmd.Operations.All(o => o is UnsupportedStatementOp || o is SetPropertyOp { TargetKey: "status" });
            if (!placeholder)
                continue;
            var method = CommandMethod(cmd.CommandName);
            if (method is null)
                continue;
            var isRefresh = refresh is not null && refresh.Bindings.TryGetValue("Command", out var cb2) &&
                            MauiNaming.NormalizeCommandPath(cb2.Path) == cmd.CommandName;
            try
            {
                var op = LowerCommand(cmd, method, isRefresh ? refreshingKey : null);
                cmd.Operations.Clear();
                cmd.Operations.Add(op);
                _loweredCommand = true;
                _usedEndpoint |= op.Body.Contains("Http get:", StringComparison.Ordinal) ||
                                 op.FollowUps.Any(f => f.Body.Contains("Http get:", StringComparison.Ordinal));
                Info(method, cmd.CommandName, $"Lowered {cmd.CommandName} ({method.Identifier.Text}) from C# to MVU messages.");
                if (isRefresh)
                    refresh!.Attributes[LoweredRefreshAttribute] = "true";
                if (isRefresh && page.RefreshOnAppearing)
                    _vm.InitCmdExpr = $"(Cmd delay: 0 msg: #{{ #type -> #{cmd.MessageSymbol} }})";
            }
            catch (NotLowerable ex)
            {
                Gap(ex.Node, cmd.CommandName, $"{cmd.CommandName} not lowered: {ex.Message}");
            }
        }

        var list = FindSelectionList(page.RootContent);
        if (list is not null && _vm.SelectionBranchBody is null && list.Attributes.TryGetValue("SelectionChanged", out var handlerName) && _pageClass is not null &&
            _pageClass.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == handlerName) is { } handler)
        {
            try
            {
                var scope = new Scope(this, "model");
                var argsName = handler.ParameterList.Parameters.Count > 1 ? handler.ParameterList.Parameters[1].Identifier.Text : "e";
                scope.SelectionArgs = argsName;
                scope.Ui.Add(handler.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text ?? "sender");
                var body = scope.Block(Statements(handler));
                _vm.SelectionBranchBody = scope.Render(body, extraTemps: "item", prologue: "item := msg at: #value.");
                Info(handler, handlerName, $"Lowered selection handler {handlerName} from C#.");
            }
            catch (NotLowerable ex)
            {
                Gap(ex.Node, handlerName, $"Selection handler {handlerName} not lowered: {ex.Message}");
            }
        }
    }

    MethodDeclarationSyntax? CommandMethod(string commandName)
    {
        // `public ICommand RefreshCommand => _refreshCommand ??= new AsyncCommand(ExecuteRefreshCommand);`
        var prop = _vmClass!.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.Text == commandName);
        var creation = prop?.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().FirstOrDefault();
        var target = creation?.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
        if (target is null)
        {
            // [RelayCommand] Task RefreshAsync() → RefreshCommand
            var stem = commandName.EndsWith("Command", StringComparison.Ordinal) ? commandName[..^7] : commandName;
            return _vmClass.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m =>
                (m.Identifier.Text == stem || m.Identifier.Text == stem + "Async") &&
                m.AttributeLists.SelectMany(a => a.Attributes).Any(a => a.Name.ToString().Contains("RelayCommand")));
        }
        var methodName = target switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            LambdaExpressionSyntax { ExpressionBody: InvocationExpressionSyntax call } => call.Expression.ToString(),
            _ => null
        };
        return methodName is null ? null : VmMethod(methodName);
    }

    MethodDeclarationSyntax? VmMethod(string name) =>
        _vmClass?.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == name);

    MethodDeclarationSyntax? PageMethod(string name) =>
        _pageClass?.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == name);

    // ================= commands (CPS over awaits) =================

    RawBranchOp LowerCommand(MauiCommandInfo cmd, MethodDeclarationSyntax method, string? refreshingKey)
    {
        var sym = cmd.MessageSymbol;
        var followUps = new List<(string, string)>();
        var scope = new Scope(this, "model") { CommandSymbol = sym, FollowUps = followUps };
        if (refreshingKey is not null)
            scope.Lines.Add($"next := next at: #{refreshingKey} putImmutable: true.");
        var lines = scope.Block(Statements(method));
        return new RawBranchOp(scope.Render(lines), followUps);
    }

    static IEnumerable<StatementSyntax> Statements(BaseMethodDeclarationSyntax m) =>
        m.Body is { } body ? body.Statements
        : m.ExpressionBody is { } e ? new StatementSyntax[] { SyntaxFactory.ExpressionStatement(e.Expression) }
        : Array.Empty<StatementSyntax>();

    /// <summary>Translation state for one MVU branch: emitted lines plus local → TalkDSL bindings.</summary>
    sealed class Scope
    {
        readonly MauiServiceLowering _o;
        public Scope(MauiServiceLowering owner, string modelVar)
        {
            _o = owner;
            ModelVar = modelVar;
        }

        public string ModelVar { get; }
        public List<string> Lines { get; } = new();
        public Dictionary<string, string> Locals { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> LocalTypes { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Ui { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Temps { get; } = new(StringComparer.Ordinal) { "next" };
        public string? SelectionArgs { get; set; }
        public string? CommandSymbol { get; set; }
        public List<(string, string)> FollowUps { get; set; } = new();
        public List<StatementSyntax> Finally { get; set; } = new();
        public CatchClauseSyntax? Catch { get; set; }
        int _depth;

        public string Render(List<string> body, string? extraTemps = null, string? prologue = null)
        {
            var temps = string.Join(" ", Temps.Concat(extraTemps is null ? Array.Empty<string>() : new[] { extraTemps }));
            var sb = new StringBuilder();
            sb.AppendLine($"| {temps} |");
            if (prologue is not null)
                sb.AppendLine(prologue);
            sb.AppendLine($"next := {ModelVar}.");
            foreach (var l in body)
                sb.AppendLine(l);
            var lastStatement = body.LastOrDefault(l => l.Length > 0 && !char.IsWhiteSpace(l[0]));
            if (lastStatement is not null && lastStatement.StartsWith("^ ", StringComparison.Ordinal))
                return sb.ToString().TrimEnd();
            sb.Append("next");
            return sb.ToString();
        }

        public List<string> Block(IEnumerable<StatementSyntax> statements)
        {
            var saved = Lines.ToList();
            Lines.Clear();
            Lines.AddRange(saved);
            var list = statements.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                if (Statement(list[i], list.Skip(i + 1).ToList()))
                    break;
            }
            var result = Lines.ToList();
            return result;
        }

        List<string> Nested(IEnumerable<StatementSyntax> statements)
        {
            var saved = Lines.ToList();
            Lines.Clear();
            foreach (var s in statements)
                if (Statement(s, new()))
                    break;
            var inner = Lines.ToList();
            Lines.Clear();
            Lines.AddRange(saved);
            return inner;
        }

        static string Indent(IEnumerable<string> lines) => string.Join("\n", lines.Select(l => "    " + l));

        /// <summary>Returns true when the statement ends the branch (await continuation / command issued).</summary>
        bool Statement(StatementSyntax s, List<StatementSyntax> rest)
        {
            if (++_depth > 64) throw new NotLowerable("nesting too deep", s);
            try
            {
                switch (s)
                {
                    case BlockSyntax b:
                        foreach (var st in b.Statements)
                            if (Statement(st, new())) return true;
                        return false;
                    case ExpressionStatementSyntax es:
                        return Expression(es.Expression, rest);
                    case LocalDeclarationStatementSyntax decl:
                        return Declaration(decl, rest);
                    case IfStatementSyntax ifs:
                        If(ifs);
                        return false;
                    case TryStatementSyntax tr:
                        return Try(tr, rest);
                    case ForEachStatementSyntax fe when fe.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword):
                        AwaitForeach(fe);
                        return true;
                    case ReturnStatementSyntax { Expression: null }:
                        Lines.Add("^ next.");
                        return true;
                    case EmptyStatementSyntax:
                        return false;
                    default:
                        throw new NotLowerable($"statement kind {s.Kind()} is not supported", s);
                }
            }
            finally { _depth--; }
        }

        bool Declaration(LocalDeclarationStatementSyntax decl, List<StatementSyntax> rest)
        {
            foreach (var v in decl.Declaration.Variables)
            {
                var name = v.Identifier.Text;
                var init = v.Initializer?.Value;
                if (init is null) continue;
                var core = Unwrap(init);
                if (core is CastExpressionSyntax cast && Ui.Contains(cast.Expression.ToString()))
                {
                    Ui.Add(name);
                    continue;
                }
                if (core is ObjectCreationExpressionSyntax opt && Simple(opt.Type).EndsWith("Options", StringComparison.Ordinal))
                {
                    Ui.Add(name);
                    continue;
                }
                if (core is InvocationExpressionSyntax inv && IsAwait(init) && _o.ResolveEndpoint(inv.Expression) is { } ep)
                {
                    AwaitEndpoint(ep, inv, name, rest);
                    return true;
                }
                Temps.Add(name);
                Lines.Add($"{name} := {Expr(init)}.");
                Locals[name] = name;
            }
            return false;
        }

        bool Expression(ExpressionSyntax e, List<StatementSyntax> rest)
        {
            var core = Unwrap(e);
            switch (core)
            {
                case AssignmentExpressionSyntax a:
                    Assign(a);
                    return false;
                case InvocationExpressionSyntax inv:
                    return Invocation(inv, rest);
                case IdentifierNameSyntax or MemberAccessExpressionSyntax when IsMainThreadMethodGroup(core):
                    return Invocation(SyntaxFactory.InvocationExpression(core), rest);
                default:
                    throw new NotLowerable("expression statement is not supported", e);
            }
        }

        static bool IsMainThreadMethodGroup(ExpressionSyntax e) => e is MemberAccessExpressionSyntax;

        void Assign(AssignmentExpressionSyntax a)
        {
            if (a.Left is MemberAccessExpressionSyntax lm && (Ui.Contains(lm.Expression.ToString()) || lm.Name.Identifier.Text == "SelectedItem"))
                return;
            var target = a.Left.ToString().Replace("this.", "");
            if (_o.VmKey(target) is { } key)
            {
                Lines.Add($"next := next at: #{key} putImmutable: {Expr(a.Right)}.");
                return;
            }
            if (a.Left is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax obj } m && Locals.TryGetValue(obj.Identifier.Text, out var local) &&
                LocalTypes.ContainsKey(obj.Identifier.Text))
            {
                if (IsAwait(a.Right))
                    throw new NotLowerable($"awaited call to a non-HTTP service: {Trim(a.Right)}", a);
                Lines.Add($"{local} := {local} at: #{MauiNaming.ToCamelCase(m.Name.Identifier.Text)} putImmutable: {Expr(a.Right)}.");
                return;
            }
            throw new NotLowerable($"assignment target '{target}' is not view-model state", a);
        }

        bool Invocation(InvocationExpressionSyntax inv, List<StatementSyntax> rest)
        {
            var callee = inv.Expression.ToString();
            var name = inv.Expression is MemberAccessExpressionSyntax ma ? ma.Name.Identifier.Text
                : inv.Expression is IdentifierNameSyntax id ? id.Identifier.Text : callee;
            var args = inv.ArgumentList.Arguments;

            // Main-thread marshalling: run the body inline (MVU updates are already on the UI thread).
            if (name is "InvokeOnMainThreadAsync" or "BeginInvokeOnMainThread" or "Dispatch" or "DispatchAsync" or "InvokeOnMainThread" &&
                args.Count == 1)
            {
                var arg = args[0].Expression;
                switch (arg)
                {
                    case LambdaExpressionSyntax { Block: { } blk }:
                        foreach (var st in blk.Statements) if (Statement(st, new())) return true;
                        return false;
                    case LambdaExpressionSyntax { ExpressionBody: { } body }:
                        return Expression(body, rest);
                    default:
                        return Expression(SyntaxFactory.InvocationExpression(arg), rest);
                }
            }

            if (name is "DisplayAlert" or "DisplayAlertAsync" && args.Count >= 2)
            {
                _o.EnsurePopup();
                Lines.Add("next := next at: #popupKind putImmutable: #alert.");
                Lines.Add($"next := next at: #popupTitle putImmutable: ({Expr(args[0].Expression)}) asString.");
                Lines.Add($"next := next at: #popupMessage putImmutable: ({Expr(args[1].Expression)}) asString.");
                Lines.Add($"next := next at: #popupButton putImmutable: {(args.Count > 2 ? $"({Expr(args[^1].Expression)}) asString" : "'OK'")}.");
                return false;
            }

            if (name is "OpenAsync" && callee.Contains("Browser", StringComparison.Ordinal) ||
                name is "OpenAsync" && callee.Contains("Launcher", StringComparison.Ordinal))
            {
                var url = Expr(args[0].Expression);
                Lines.Add($"^ next withCmd: ((Launcher openUrl: ({url}) asString) toCmdKey: #openUrl onSuccess: [ :ok | #ignored ] onError: [ :err | #ignored ]).");
                return true;
            }

            if (inv.Expression is MemberAccessExpressionSyntax coll && _o.VmKey(coll.Expression.ToString().Replace("this.", "")) is { } collKey)
            {
                switch (name)
                {
                    case "Clear":
                        Lines.Add($"next := next at: #{collKey} putImmutable: #( ).");
                        return false;
                    case "Add" when args.Count == 1:
                        Lines.Add($"next := next at: #{collKey} putImmutable: ((next at: #{collKey}) addImmutable: {Expr(args[0].Expression)}).");
                        return false;
                }
            }

            if (_o.ResolveEndpoint(inv.Expression) is { } ep && IsAwait(inv.Parent as ExpressionSyntax ?? inv))
            {
                AwaitEndpoint(ep, inv, null, rest);
                return true;
            }

            // Raising a view-model event: run the page handlers subscribed to it.
            if (_o.EventRaised(inv) is ({ } evName, var evArg))
            {
                foreach (var h in _o.EventHandlers(evName))
                    InlineMethod(h, evArg is null ? Array.Empty<string>() : new[] { "self", Expr(evArg) }, inv);
                return false;
            }

            // Sorted insert helper: (collection, Comparison<T>, item).
            if (_o.VmMethod(name) is { } sorted && IsSortedInsert(sorted) && args.Count == 3 &&
                _o.VmKey(args[0].Expression.ToString()) is { } targetKey && args[1].Expression is ParenthesizedLambdaExpressionSyntax cmp)
            {
                var item = Expr(args[2].Expression);
                var cond = Comparison(cmp, "e", item);
                Temps.Add("split");
                Lines.Add($"split := (next at: #{targetKey}) inject: #{{ #head -> #( ). #tail -> #( ) }} into: [ :acc :e |");
                Lines.Add($"    ((((acc at: #tail) size) > 0) or: [ {cond} ])");
                Lines.Add("        ifTrue: [ acc at: #tail putImmutable: ((acc at: #tail) addImmutable: e) ]");
                Lines.Add("        ifFalse: [ acc at: #head putImmutable: ((acc at: #head) addImmutable: e) ] ].");
                Lines.Add($"next := next at: #{targetKey} putImmutable: ((split at: #tail) inject: ((split at: #head) addImmutable: {item}) into: [ :all :e | all addImmutable: e ]).");
                return false;
            }

            if (_o.VmMethod(name) is { } vmMethod && inv.Expression is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax })
                return InlineMethod(vmMethod, args.Select(a => Expr(a.Expression)).ToList(), inv);
            if (_o.PageMethod(name) is { } pageMethod && inv.Expression is IdentifierNameSyntax)
                return InlineMethod(pageMethod, args.Select(a => Expr(a.Expression)).ToList(), inv);

            throw new NotLowerable($"call '{Trim(inv)}' has no TalkDSL mapping", inv);
        }

        bool InlineMethod(MethodDeclarationSyntax m, IReadOnlyList<string> args, SyntaxNode at)
        {
            var saved = new Dictionary<string, string>(Locals);
            var ps = m.ParameterList.Parameters;
            for (var i = 0; i < ps.Count && i < args.Count; i++)
                Locals[ps[i].Identifier.Text] = args[i];
            try
            {
                foreach (var st in Statements(m))
                    if (Statement(st, new())) return true;
                return false;
            }
            finally
            {
                Locals.Clear();
                foreach (var kv in saved) Locals[kv.Key] = kv.Value;
            }
        }

        void If(IfStatementSyntax ifs)
        {
            string cond;
            if (ifs.Condition is IsPatternExpressionSyntax { Pattern: DeclarationPatternSyntax { Designation: SingleVariableDesignationSyntax d } dp } isp)
            {
                var source = Expr(isp.Expression);
                Locals[d.Identifier.Text] = source;
                LocalTypes[d.Identifier.Text] = Simple(dp.Type);
                cond = $"({source}) notNil";
            }
            else
                cond = Expr(ifs.Condition);

            var thenLines = Nested(ifs.Statement is BlockSyntax tb ? tb.Statements : new SyntaxList<StatementSyntax>(ifs.Statement));
            var elseLines = ifs.Else is null ? new List<string>()
                : Nested(ifs.Else.Statement is BlockSyntax eb ? eb.Statements : new SyntaxList<StatementSyntax>(ifs.Else.Statement));
            if (thenLines.Count == 0 && elseLines.Count == 0)
                return;
            var sb = new StringBuilder();
            sb.Append($"({cond})");
            if (thenLines.Count > 0)
                sb.Append($"\n    ifTrue: [\n{Indent(thenLines.Select(l => "    " + l))}\n    ]");
            if (elseLines.Count > 0)
                sb.Append($"\n    ifFalse: [\n{Indent(elseLines.Select(l => "    " + l))}\n    ]");
            Lines.Add(sb + ".");
        }

        bool Try(TryStatementSyntax tr, List<StatementSyntax> rest)
        {
            var catchClause = tr.Catches.FirstOrDefault();
            var emptyCatch = catchClause is not null && catchClause.Block.Statements.Count == 0;
            var savedCatch = Catch;
            var savedFinally = Finally;
            if (catchClause is not null && !emptyCatch)
                Catch = catchClause;
            if (tr.Finally is not null)
                Finally = tr.Finally.Block.Statements.Concat(rest).ToList();

            var ended = false;
            foreach (var st in tr.Block.Statements)
            {
                try
                {
                    if (Statement(st, new())) { ended = true; break; }
                }
                catch (NotLowerable ex) when (emptyCatch)
                {
                    // C# swallows the failure: the migrated app takes the same path.
                    _o.Info(st, "try", $"Skipped (its empty catch makes it optional): {Trim(st)} — {ex.Message}");
                    break;
                }
            }
            Catch = savedCatch;
            if (ended)
            {
                Finally = savedFinally;
                return true;
            }
            Finally = savedFinally;
            if (tr.Finally is not null)
                foreach (var st in tr.Finally.Block.Statements)
                    if (Statement(st, new())) return true;
            return false;
        }

        // ---- awaits ----

        void AwaitEndpoint(Endpoint ep, InvocationExpressionSyntax call, string? resultVar, List<StatementSyntax> rest)
        {
            var step = _o.NextStep(CommandSymbol ?? "task");
            var args = call.ArgumentList.Arguments.Select(a => Expr(a.Expression)).ToList();
            Lines.Add($"^ next withCmd: ((Http get: {_o.UrlExpr(ep, args)})");
            Lines.Add($"    toCmdKey: #{step}");
            Lines.Add($"    onSuccess: [ :body | #{{ #type -> #{step}Loaded. #payload -> body }} ]");
            Lines.Add($"    onError: [ :err | #{{ #type -> #{step}Failed. #error -> err }} ]).");

            var cont = Continuation();
            cont.Temps.Add(resultVar ?? "result");
            cont.Lines.Add($"{resultVar ?? "result"} := {_o.DecodeExpr(ep, "((msg at: #payload) asString parseJson)")}.");
            if (resultVar is not null) cont.Locals[resultVar] = resultVar;
            var body = cont.Block(rest.Concat(Finally));
            FollowUps.Add(($"{step}Loaded", cont.Render(body)));
            FollowUps.Add(($"{step}Failed", FailureBranch()));
        }

        Scope Continuation()
        {
            var c = new Scope(_o, "model") { CommandSymbol = CommandSymbol, FollowUps = FollowUps };
            foreach (var kv in Locals) if (!Temps.Contains(kv.Key)) c.Locals[kv.Key] = kv.Value;
            foreach (var kv in LocalTypes) c.LocalTypes[kv.Key] = kv.Value;
            return c;
        }

        string FailureBranch(bool stale = false)
        {
            var f = new Scope(_o, "model") { CommandSymbol = CommandSymbol, FollowUps = FollowUps };
            if (stale)
                f.Lines.Add($"((msg at: #generation) = (model at: #{CommandSymbol}Generation)) ifFalse: [ ^ model ].");
            if (Catch is { } c)
            {
                if (c.Declaration?.Identifier.Text is { Length: > 0 } ex)
                    f.Locals[ex] = "__error__";
                f.Block(c.Block.Statements);
            }
            if (stale)
                f.Lines.Add($"next := next at: #{CommandSymbol}Generation putImmutable: (model at: #{CommandSymbol}Generation) + 1.");
            var body = f.Block(Finally);
            return f.Render(body);
        }

        /// <summary>
        /// <c>await foreach (var x in Source(n))</c> over an async iterator that loads a list of ids and then
        /// each item: one request for the list, a batch for the items, and a per-item branch.
        /// </summary>
        void AwaitForeach(ForEachStatementSyntax fe)
        {
            var source = Unwrap(fe.Expression) as InvocationExpressionSyntax
                ?? throw new NotLowerable("await foreach source is not a method call", fe);
            var iterator = _o.VmMethod(source.Expression.ToString())
                ?? throw new NotLowerable($"async iterator '{source.Expression}' not found", fe);
            var fan = _o.AnalyzeFanOut(iterator, source)
                ?? throw new NotLowerable($"async iterator '{iterator.Identifier.Text}' is not a list-then-items fan-out", iterator);

            var sym = CommandSymbol ?? "task";
            _o.EnsureProp($"{sym}Generation", "0");
            _o.EnsureProp($"{sym}Pending", "0");
            Lines.Add($"next := next at: #{sym}Generation putImmutable: (next at: #{sym}Generation) + 1.");
            Lines.Add($"^ next withCmd: ((Http get: {_o.UrlExpr(fan.List, Array.Empty<string>())})");
            Lines.Add($"    toCmdKey: #{sym}Ids");
            Lines.Add($"    onSuccess: [ :body | #{{ #type -> #{sym}Ids. #payload -> body. #generation -> (next at: #{sym}Generation) }} ]");
            Lines.Add($"    onError: [ :err | #{{ #type -> #{sym}Failed. #error -> err. #generation -> (next at: #{sym}Generation) }} ]).");

            // Ids arrived → request each item.
            var ids = Continuation();
            ids.Temps.Add("ids");
            ids.Lines.Add($"((msg at: #generation) = (model at: #{sym}Generation)) ifFalse: [ ^ model ].");
            ids.Lines.Add($"ids := {_o.TakeExpr("((msg at: #payload) asString parseJson)", fan.Limit)}.");
            var done = Continuation();
            var doneBody = done.Block(Finally);
            ids.Lines.Add($"(ids size = 0) ifTrue: [");
            foreach (var l in doneBody) ids.Lines.Add("    " + l);
            ids.Lines.Add("    ^ next ].");
            ids.Lines.Add($"next := next at: #{sym}Pending putImmutable: ids size.");
            ids.Lines.Add($"^ next withCmd: (Cmd batch: (ids collect: [ :id |");
            ids.Lines.Add($"    (Http get: {_o.UrlExpr(fan.Item, new[] { "id" })})");
            ids.Lines.Add($"        toCmdKey: ('{sym}-' , id asString)");
            ids.Lines.Add($"        onSuccess: [ :body | #{{ #type -> #{sym}Item. #payload -> body. #generation -> (model at: #{sym}Generation) }} ]");
            ids.Lines.Add($"        onError: [ :err | #{{ #type -> #{sym}Failed. #error -> err. #generation -> (model at: #{sym}Generation) }} ] ])).");
            FollowUps.Add(($"{sym}Ids", ids.Render(ids.Lines)));

            // One item → per-item body, then finish when the last one lands.
            var item = Continuation();
            var var = fe.Identifier.Text;
            item.Temps.Add(var);
            item.Lines.Add($"((msg at: #generation) = (model at: #{sym}Generation)) ifFalse: [ ^ model ].");
            item.Lines.Add($"{var} := {_o.DecodeExpr(fan.Item, "((msg at: #payload) asString parseJson)")}.");
            item.Locals[var] = var;
            item.LocalTypes[var] = fan.Item.ItemType ?? "";
            item.Block(fe.Statement is BlockSyntax b ? b.Statements : new SyntaxList<StatementSyntax>(fe.Statement));
            item.Lines.Add($"next := next at: #{sym}Pending putImmutable: (next at: #{sym}Pending) - 1.");
            var finish = Continuation();
            var finishBody = finish.Block(Finally);
            if (finishBody.Count > 0)
            {
                item.Lines.Add($"((next at: #{sym}Pending) <= 0) ifTrue: [");
                foreach (var l in finishBody) item.Lines.Add("    " + l);
                item.Lines.Add("    ^ next ].");
            }
            FollowUps.Add(($"{sym}Item", item.Render(item.Lines)));
            FollowUps.Add(($"{sym}Failed", FailureBranch(stale: true)));
        }

        // ---- expressions ----

        public string Expr(ExpressionSyntax e) => _o.Translate(e, this);

        static bool IsAwait(ExpressionSyntax? e)
        {
            for (var x = e; x is not null; x = x.Parent as ExpressionSyntax)
                if (x is AwaitExpressionSyntax) return true;
            return e is not null && e.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any();
        }

        string Comparison(ParenthesizedLambdaExpressionSyntax cmp, string existing, string inserted)
        {
            // Insert before the first element e where comparison(e, item) >= 0.
            var ps = cmp.ParameterList.Parameters;
            var saved = new Dictionary<string, string>(Locals);
            Locals[ps[0].Identifier.Text] = existing;
            Locals[ps[1].Identifier.Text] = inserted;
            try
            {
                if (cmp.ExpressionBody is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "CompareTo" } ma } call)
                    return $"({Expr(ma.Expression)}) >= ({Expr(call.ArgumentList.Arguments[0].Expression)})";
                throw new NotLowerable("comparison lambda is not a CompareTo call", cmp);
            }
            finally
            {
                Locals.Clear();
                foreach (var kv in saved) Locals[kv.Key] = kv.Value;
            }
        }

        /// <summary>Insert-before-first-match helpers: <c>if (comparison(existing, item) &gt;= 0) collection.Insert(index, item)</c>.</summary>
        static bool IsSortedInsert(MethodDeclarationSyntax m) =>
            m.ParameterList.Parameters.Any(p => p.Type?.ToString().StartsWith("Comparison", StringComparison.Ordinal) == true) &&
            m.DescendantNodes().OfType<BinaryExpressionSyntax>().Any(b => b.IsKind(SyntaxKind.GreaterThanOrEqualExpression) && b.Right.ToString() == "0") &&
            m.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => i.Expression.ToString().EndsWith(".Insert", StringComparison.Ordinal));
    }

    // ================= fan-out analysis =================

    sealed record FanOut(Endpoint List, Endpoint Item, string? Limit);

    FanOut? AnalyzeFanOut(MethodDeclarationSyntax iterator, InvocationExpressionSyntax call)
    {
        Endpoint? list = null, item = null;
        foreach (var inv in iterator.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (ResolveEndpoint(inv.Expression) is { IsList: true } l && inv.ArgumentList.Arguments.Count == 0)
                list ??= l;
            if (inv.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Select" } && inv.ArgumentList.Arguments.Count == 1)
            {
                var sel = inv.ArgumentList.Arguments[0].Expression;
                var target = sel switch
                {
                    LambdaExpressionSyntax { ExpressionBody: InvocationExpressionSyntax body } => body.Expression,
                    _ => sel
                };
                if (ResolveEndpoint(target) is { IsList: false } it)
                    item ??= it;
            }
        }
        if (list is null || item is null)
            return null;

        // `while (… && storyCount-- > 0)` bounded by the iterator's count parameter.
        string? limit = null;
        var ps = iterator.ParameterList.Parameters;
        for (var i = 0; i < ps.Count; i++)
        {
            var p = ps[i].Identifier.Text;
            if (!iterator.DescendantNodes().OfType<PostfixUnaryExpressionSyntax>().Any(u => u.Operand.ToString() == p))
                continue;
            var arg = i < call.ArgumentList.Arguments.Count ? call.ArgumentList.Arguments[i].Expression : ps[i].Default?.Value;
            limit = arg is null ? null : ConstantNumber(arg);
        }
        return new FanOut(list, item, limit);
    }

    // ================= expressions =================

    string Translate(ExpressionSyntax e, Scope s, int depth = 0)
    {
        if (depth > 40) throw new NotLowerable("expression too deep", e);
        string T(ExpressionSyntax x) => Translate(x, s, depth + 1);
        switch (e)
        {
            case AwaitExpressionSyntax aw:
                throw new NotLowerable($"await of '{Trim(aw.Expression)}' has no TalkDSL mapping", aw);
            case ParenthesizedExpressionSyntax p:
                return T(p.Expression);
            case CastExpressionSyntax c:
                return T(c.Expression);
            case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } bang:
                return T(bang.Operand);
            case LiteralExpressionSyntax lit:
                return Literal(lit);
            case InterpolatedStringExpressionSyntax interp:
            {
                var parts = interp.Contents.Select(c => c switch
                {
                    InterpolatedStringTextSyntax t => Quote(t.TextToken.ValueText),
                    InterpolationSyntax i => $"({T(i.Expression)}) asString",
                    _ => "''"
                }).ToList();
                return parts.Count == 0 ? "''" : "(" + string.Join(" , ", parts) + ")";
            }
            case IdentifierNameSyntax id:
            {
                var n = id.Identifier.Text;
                if (s.Locals.TryGetValue(n, out var local))
                    return local == "__error__" ? "((msg at: #error) asString)" : local;
                if (VmKey(n) is { } key)
                    return $"(next at: #{key})";
                if (s.Locals.TryGetValue("this", out var self) && DtoMember(s.LocalTypes.GetValueOrDefault("this") ?? "", n, self, s, depth) is { } member)
                    return member;
                if (ConstantValue(id) is { } c)
                    return c;
                throw new NotLowerable($"unknown name '{n}'", id);
            }
            case MemberAccessExpressionSyntax ma:
                return MemberAccess(ma, s, depth);
            case PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not:
                return $"({T(not.Operand)}) not";
            case PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } neg:
                return $"({T(neg.Operand)}) negated";
            case BinaryExpressionSyntax b:
                return Binary(b, s, depth);
            case ConditionalExpressionSyntax c:
                return $"(({T(c.Condition)}) ifTrue: [ {T(c.WhenTrue)} ] ifFalse: [ {T(c.WhenFalse)} ])";
            case SwitchExpressionSyntax sw:
                return Switch(sw, s, depth);
            case InvocationExpressionSyntax inv:
                return Invocation(inv, s, depth);
            case ObjectCreationExpressionSyntax oc when Simple(oc.Type) is "DateTimeOffset" or "DateTime" &&
                                                        oc.ArgumentList?.Arguments.Count >= 3 &&
                                                        oc.ArgumentList.Arguments[0].Expression.ToString() == "1970":
                return "0";
            case IsPatternExpressionSyntax isp:
                return $"({PatternCondition(T(isp.Expression), isp.Pattern, s, depth)})";
            default:
                throw new NotLowerable($"expression '{Trim(e)}' has no TalkDSL mapping", e);
        }
    }

    string MemberAccess(MemberAccessExpressionSyntax ma, Scope s, int depth)
    {
        var owner = ma.Expression.ToString();
        var name = ma.Name.Identifier.Text;
        string T(ExpressionSyntax x) => Translate(x, s, depth + 1);

        if (owner is "DateTimeOffset" or "DateTime" && name is "UtcNow" or "Now")
            return "('' nowUnixSeconds)";
        if (owner == "string" && name == "Empty")
            return "''";
        if (owner == s.SelectionArgs && name == "CurrentSelection")
            return "#( item )";

        switch (name)
        {
            case "TotalSeconds": return T(ma.Expression);
            case "TotalMinutes": return $"(({T(ma.Expression)}) / 60.0)";
            case "TotalHours": return $"(({T(ma.Expression)}) / 3600.0)";
            case "TotalDays": return $"(({T(ma.Expression)}) / 86400.0)";
            case "Length" or "Count": return $"({T(ma.Expression)}) size";
            case "Message" when s.Locals.TryGetValue(owner, out var ex) && ex == "__error__":
                return "((msg at: #error) asString)";
        }

        if (owner == "this")
            return Translate(ma.Name, s, depth + 1);

        if (ma.Expression is IdentifierNameSyntax obj && s.Locals.TryGetValue(obj.Identifier.Text, out var local))
        {
            var type = s.LocalTypes.GetValueOrDefault(obj.Identifier.Text);
            return DtoMember(type ?? "", name, local, s, depth) ?? $"({local} at: #{MauiNaming.ToCamelCase(name)})";
        }

        if (ConstantValue(ma) is { } c)
            return c;
        // Enum members, including enums from referenced packages that are not in the project sources.
        if (ma.Expression is IdentifierNameSyntax && char.IsUpper(owner[0]) && char.IsUpper(name[0]) && FindClass(owner) is null)
            return Quote(name);
        throw new NotLowerable($"member '{Trim(ma)}' has no TalkDSL mapping", ma);
    }


    EnumDeclarationSyntax? FindEnum(string name) =>
        _classes.Values.SelectMany(c => c).Select(c => c.SyntaxTree.GetRoot()).Distinct()
            .SelectMany(r => r.DescendantNodes().OfType<EnumDeclarationSyntax>())
            .FirstOrDefault(e => e.Identifier.Text == name);

    /// <summary>DTO member on a decoded item: JSON fields read the dictionary; computed members are inlined.</summary>
    string? DtoMember(string type, string member, string itemExpr, Scope s, int depth)
    {
        var cls = FindClass(type);
        if (cls is null)
            return null;
        var prop = cls.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.Text == member);
        var computed = prop?.ExpressionBody?.Expression
            ?? prop?.AccessorList?.Accessors.FirstOrDefault(a => a.Keyword.IsKind(SyntaxKind.GetKeyword))?.ExpressionBody?.Expression;
        if (computed is null)
            return prop is null ? null : $"({itemExpr} at: #{MauiNaming.ToCamelCase(member)})";

        var inner = new Scope(this, "model") { SelectionArgs = s.SelectionArgs };
        inner.Locals["this"] = itemExpr;
        inner.LocalTypes["this"] = type;
        return Translate(computed, inner, depth + 1);
    }

    string Binary(BinaryExpressionSyntax b, Scope s, int depth)
    {
        string T(ExpressionSyntax x) => Translate(x, s, depth + 1);
        var l = T(b.Left);
        var r = T(b.Right);
        return b.Kind() switch
        {
            SyntaxKind.LogicalAndExpression => $"(({l}) and: [ {r} ])",
            SyntaxKind.LogicalOrExpression => $"(({l}) or: [ {r} ])",
            SyntaxKind.EqualsExpression => r == "nil" ? $"({l}) isNil" : $"(({l}) = ({r}))",
            SyntaxKind.NotEqualsExpression => r == "nil" ? $"({l}) notNil" : $"(({l}) = ({r})) not",
            SyntaxKind.LessThanExpression => $"(({l}) < ({r}))",
            SyntaxKind.LessThanOrEqualExpression => $"(({l}) <= ({r}))",
            SyntaxKind.GreaterThanExpression => $"(({l}) > ({r}))",
            SyntaxKind.GreaterThanOrEqualExpression => $"(({l}) >= ({r}))",
            SyntaxKind.AddExpression when IsStringy(b.Left) || IsStringy(b.Right) => $"(({l}) asString , ({r}) asString)",
            SyntaxKind.AddExpression => $"(({l}) + ({r}))",
            SyntaxKind.SubtractExpression => $"(({l}) - ({r}))",
            SyntaxKind.MultiplyExpression => $"(({l}) * ({r}))",
            SyntaxKind.DivideExpression => $"(({l}) / ({r}))",
            SyntaxKind.CoalesceExpression => $"(({l}) ifNil: [ {r} ])",
            _ => throw new NotLowerable($"operator {b.OperatorToken.Text} has no TalkDSL mapping", b)
        };
    }

    static bool IsStringy(ExpressionSyntax e) =>
        e is InterpolatedStringExpressionSyntax || e is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression };

    string Switch(SwitchExpressionSyntax sw, Scope s, int depth)
    {
        var subject = Translate(sw.GoverningExpression, s, depth + 1);
        var result = "''";
        foreach (var arm in sw.Arms.Reverse())
        {
            var inner = new Scope(this, "model") { SelectionArgs = s.SelectionArgs };
            foreach (var kv in s.Locals) inner.Locals[kv.Key] = kv.Value;
            foreach (var kv in s.LocalTypes) inner.LocalTypes[kv.Key] = kv.Value;
            var cond = PatternCondition(subject, arm.Pattern, inner, depth);
            if (arm.WhenClause is { } when)
                cond = cond == "true" ? Translate(when.Condition, inner, depth + 1) : $"(({cond}) and: [ {Translate(when.Condition, inner, depth + 1)} ])";
            var value = arm.Expression is ThrowExpressionSyntax ? "''" : Translate(arm.Expression, inner, depth + 1);
            result = cond == "true" ? value : $"(({cond}) ifTrue: [ {value} ] ifFalse: [ {result} ])";
        }
        return result;
    }

    string PatternCondition(string subject, PatternSyntax pattern, Scope s, int depth)
    {
        switch (pattern)
        {
            case DiscardPatternSyntax:
                return "true";
            case DeclarationPatternSyntax { Designation: SingleVariableDesignationSyntax d }:
                s.Locals[d.Identifier.Text] = subject;
                return "true";
            case VarPatternSyntax { Designation: SingleVariableDesignationSyntax v }:
                s.Locals[v.Identifier.Text] = subject;
                return "true";
            case ConstantPatternSyntax { Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } }:
                return $"({subject}) isNil";
            case ConstantPatternSyntax cp:
                return $"(({subject}) = ({Translate(cp.Expression, s, depth + 1)}))";
            case RelationalPatternSyntax rp:
                return $"(({subject}) {rp.OperatorToken.Text} ({Translate(rp.Expression, s, depth + 1)}))";
            case BinaryPatternSyntax bp:
            {
                var l = PatternCondition(subject, bp.Left, s, depth);
                var r = PatternCondition(subject, bp.Right, s, depth);
                return bp.OperatorToken.IsKind(SyntaxKind.AndKeyword) ? $"(({l}) and: [ {r} ])" : $"(({l}) or: [ {r} ])";
            }
            case UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } } }:
                return $"({subject}) notNil";
            case TypePatternSyntax:
                return "true";
            default:
                throw new NotLowerable($"pattern '{pattern}' has no TalkDSL mapping", pattern);
        }
    }

    string Invocation(InvocationExpressionSyntax inv, Scope s, int depth)
    {
        string T(ExpressionSyntax x) => Translate(x, s, depth + 1);
        var args = inv.ArgumentList.Arguments;
        var callee = inv.Expression.ToString();
        var name = inv.Expression is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : callee;
        var recv = inv.Expression is MemberAccessExpressionSyntax mm ? mm.Expression : null;

        switch (callee)
        {
            case "string.IsNullOrEmpty" or "String.IsNullOrEmpty":
                return $"({T(args[0].Expression)}) isNullOrEmpty";
            case "string.IsNullOrWhiteSpace" or "String.IsNullOrWhiteSpace":
                return $"({T(args[0].Expression)}) isNullOrWhiteSpace";
            case "Math.Floor":
                return $"({T(args[0].Expression)}) floor";
            case "Math.Ceiling":
                return $"({T(args[0].Expression)}) ceiling";
            case "Math.Round":
                return $"({T(args[0].Expression)}) rounded";
            case "Math.Abs":
                return $"({T(args[0].Expression)}) abs";
            case "TimeSpan.FromSeconds":
                return T(args[0].Expression);
            case "TimeSpan.FromMinutes":
                return $"(({T(args[0].Expression)}) * 60)";
            case "TimeSpan.FromHours":
                return $"(({T(args[0].Expression)}) * 3600)";
            case "TimeSpan.FromDays":
                return $"(({T(args[0].Expression)}) * 86400)";
            case "DateTimeOffset.FromUnixTimeSeconds":
                return T(args[0].Expression);
        }

        switch (name)
        {
            case "AddSeconds" when recv is not null: return $"(({T(recv)}) + ({T(args[0].Expression)}))";
            case "AddMinutes" when recv is not null: return $"(({T(recv)}) + (({T(args[0].Expression)}) * 60))";
            case "AddHours" when recv is not null: return $"(({T(recv)}) + (({T(args[0].Expression)}) * 3600))";
            case "AddDays" when recv is not null: return $"(({T(recv)}) + (({T(args[0].Expression)}) * 86400))";
            case "ToUnixTimeSeconds" when recv is not null: return T(recv);
            case "Equals" when recv is not null && args.Count == 1: return $"(({T(recv)}) = ({T(args[0].Expression)}))";
            case "ToString" when recv is not null && args.Count == 0: return $"({T(recv)}) asString";
            case "ToUpper" or "ToUpperInvariant" when recv is not null: return $"({T(recv)}) asUppercase";
            case "ToLower" or "ToLowerInvariant" when recv is not null: return $"({T(recv)}) asLowercase";
            case "Trim" when recv is not null && args.Count == 0: return $"({T(recv)}) trim";
            case "Contains" when recv is not null && args.Count == 1: return $"(({T(recv)}) includesSubstring: ({T(args[0].Expression)}))";
            case "FirstOrDefault" when recv is not null && args.Count == 0 && recv.ToString().EndsWith("CurrentSelection", StringComparison.Ordinal):
                return "item";
            case "Any" when recv is not null && args.Count == 1 && args[0].Expression is SimpleLambdaExpressionSyntax lam:
                return $"(({T(recv)}) select: [ :{lam.Parameter.Identifier.Text} | {Lambda(lam, s, depth)} ]) size > 0";
            case "Any" when recv is not null && args.Count == 0:
                return $"(({T(recv)}) size > 0)";
        }

        // `ToString()` on a DTO / inlined helper methods (static or instance) of the owning class.
        var ownerType = s.LocalTypes.GetValueOrDefault("this");
        if (ownerType is not null && FindClass(ownerType) is { } dto)
        {
            var method = dto.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(x => x.Identifier.Text == name && x.ParameterList.Parameters.Count == args.Count);
            if (method is not null && recv is null or ThisExpressionSyntax)
                return InlineExpressionMethod(method, args.Select(a => T(a.Expression)).ToList(), s, depth);
        }
        throw new NotLowerable($"call '{Trim(inv)}' has no TalkDSL mapping", inv);
    }

    string Lambda(SimpleLambdaExpressionSyntax lam, Scope s, int depth)
    {
        var inner = new Scope(this, "model") { SelectionArgs = s.SelectionArgs };
        foreach (var kv in s.Locals) inner.Locals[kv.Key] = kv.Value;
        foreach (var kv in s.LocalTypes) inner.LocalTypes[kv.Key] = kv.Value;
        var p = lam.Parameter.Identifier.Text;
        inner.Locals[p] = p;
        // Element type: the collection's DTO when known.
        inner.LocalTypes[p] = s.LocalTypes.Values.FirstOrDefault(t => FindClass(t) is not null) ?? "";
        return lam.ExpressionBody is { } body ? Translate(body, inner, depth + 1) : throw new NotLowerable("block lambda", lam);
    }

    /// <summary>Expression-bodied or <c>var …; return …;</c> methods, inlined with parameters bound.</summary>
    string InlineExpressionMethod(MethodDeclarationSyntax method, IReadOnlyList<string> args, Scope s, int depth)
    {
        var inner = new Scope(this, "model") { SelectionArgs = s.SelectionArgs };
        foreach (var kv in s.Locals) inner.Locals[kv.Key] = kv.Value;
        foreach (var kv in s.LocalTypes) inner.LocalTypes[kv.Key] = kv.Value;
        var ps = method.ParameterList.Parameters;
        for (var i = 0; i < ps.Count && i < args.Count; i++)
            inner.Locals[ps[i].Identifier.Text] = args[i];
        if (method.ExpressionBody is { } eb)
            return Translate(eb.Expression, inner, depth + 1);
        if (method.Body is null)
            throw new NotLowerable("method has no body", method);
        foreach (var st in method.Body.Statements)
        {
            switch (st)
            {
                case LocalDeclarationStatementSyntax decl:
                    foreach (var v in decl.Declaration.Variables)
                        inner.Locals[v.Identifier.Text] = v.Initializer is null ? "nil" : "(" + Translate(v.Initializer.Value, inner, depth + 1) + ")";
                    break;
                case ReturnStatementSyntax { Expression: { } ret }:
                    return Translate(ret, inner, depth + 1);
                default:
                    throw new NotLowerable($"statement '{Trim(st)}' in {method.Identifier.Text} cannot be inlined", st);
            }
        }
        throw new NotLowerable($"{method.Identifier.Text} does not return a value", method);
    }

    static string Literal(LiteralExpressionSyntax lit) => lit.Token.Value switch
    {
        null => "nil",
        bool b => b ? "true" : "false",
        string str => Quote(str),
        char ch => Quote(ch.ToString()),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        var o => o.ToString() ?? "nil"
    };

    // ================= decoding =================

    string DecodeExpr(Endpoint ep, string jsonExpr)
    {
        if (ep.ItemType is null || FindClass(ep.ItemType) is not { } dto)
            return jsonExpr;
        var helper = "decode" + ep.ItemType;
        if (_helpersAdded.Add(_vm.ClassName + "/" + helper))
        {
            var fields = new List<string>();
            var computedBound = BoundItemPaths();
            foreach (var p in dto.Members.OfType<PropertyDeclarationSyntax>())
            {
                var isComputed = p.ExpressionBody is not null ||
                                 p.AccessorList?.Accessors.Any(a => a.ExpressionBody is not null || a.Body is not null) == true;
                if (isComputed)
                    continue;
                var jsonName = p.AttributeLists.SelectMany(a => a.Attributes)
                    .Where(a => a.Name.ToString() is "JsonProperty" or "JsonPropertyName" or "JsonPropertyAttribute" or "JsonPropertyNameAttribute")
                    .Select(a => a.ArgumentList?.Arguments.FirstOrDefault()?.Expression is { } x ? ConstantString(x) : null)
                    .FirstOrDefault(x => x is not null) ?? MauiNaming.ToCamelCase(p.Identifier.Text);
                var fallback = Simple(p.Type) switch
                {
                    "string" or "String" => " ifNil: [ '' ]",
                    "int" or "long" or "double" or "float" or "decimal" or "Int32" or "Int64" or "Double" => " ifNil: [ 0 ]",
                    "bool" or "Boolean" => " ifNil: [ false ]",
                    _ => ""
                };
                var hasJsonAttr = p.AttributeLists.SelectMany(a => a.Attributes).Any(a => a.Name.ToString().StartsWith("JsonProperty", StringComparison.Ordinal));
                if (!hasJsonAttr && p.AccessorList?.Accessors.Any(a => a.Keyword.IsKind(SyntaxKind.SetKeyword)) == true && dto.Members.OfType<PropertyDeclarationSyntax>().Any(x => x.AttributeLists.Count > 0))
                    continue;
                fields.Add($"#{MauiNaming.ToCamelCase(p.Identifier.Text)} -> ((json at: {Quote(jsonName)}){fallback})");
            }

            var sb = new StringBuilder();
            sb.AppendLine($"{{cls}} >> {helper}: json [");
            sb.AppendLine("    | item |");
            sb.AppendLine($"    item := #{{ {string.Join(". ", fields)} }}.");
            foreach (var path in computedBound)
            {
                var member = dto.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.Text == path);
                if (member is null || member.ExpressionBody is null && member.AccessorList?.Accessors.All(a => a.ExpressionBody is null) != false)
                    continue;
                try
                {
                    var scope = new Scope(this, "model");
                    var value = DtoMember(ep.ItemType, path, "item", scope, 0);
                    sb.AppendLine($"    item := item at: #{MauiNaming.ToCamelCase(path)} putImmutable: {value}.");
                }
                catch (NotLowerable ex)
                {
                    Gap(ex.Node, $"{ep.ItemType}.{path}", $"Computed {ep.ItemType}.{path} not lowered: {ex.Message}");
                }
            }
            sb.AppendLine("    ^ item");
            sb.Append(']');
            _vm.HelperMethods.Add(sb.ToString());
        }
        return ep.IsList
            ? $"(({jsonExpr}) ifNil: [ #( ) ]) collect: [ :json | self {helper}: json ]"
            : $"self {helper}: {jsonExpr}";
    }

    /// <summary>Binding paths used inside item templates (e.g. Description) — computed values are stored on decode.</summary>
    HashSet<string> BoundItemPaths()
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in _project.Pages.Where(p => p.ViewModel == _vm))
            Walk(page.RootContent, n =>
            {
                if (n.ItemTemplate is { } t)
                    Walk(t, x => { foreach (var b in x.Bindings.Values) paths.Add(b.Path); });
            });
        return paths;
    }

    string TakeExpr(string listExpr, string? limit) =>
        limit is null
            ? $"(({listExpr}) ifNil: [ #( ) ])"
            : $"(({listExpr}) ifNil: [ #( ) ]) inject: #( ) into: [ :acc :x | (acc size < {limit}) ifTrue: [ acc addImmutable: x ] ifFalse: [ acc ] ]";

    // ================= events =================

    /// <summary><c>_manager.RaiseEvent(this, message, nameof(PullToRefreshFailed))</c> or <c>Failed?.Invoke(this, message)</c>.</summary>
    (string Event, ExpressionSyntax? Arg)? EventRaised(InvocationExpressionSyntax inv)
    {
        var args = inv.ArgumentList.Arguments;
        if (inv.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "RaiseEvent" } && args.Count >= 3 &&
            args[2].Expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "nameof" } } nameOf)
            return (nameOf.ArgumentList.Arguments[0].Expression.ToString().Split('.').Last(), args[1].Expression);
        if (inv.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Invoke" } inv2 && args.Count == 2)
            return (inv2.Expression.ToString().TrimEnd('?'), args[1].Expression);
        if (inv.Expression is MemberBindingExpressionSyntax && inv.Parent is ConditionalAccessExpressionSyntax ca && args.Count == 2)
            return (ca.Expression.ToString(), args[1].Expression);
        return null;
    }

    IEnumerable<MethodDeclarationSyntax> EventHandlers(string eventName)
    {
        if (_pageClass is null)
            yield break;
        foreach (var a in _pageClass.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                     .Where(a => a.IsKind(SyntaxKind.AddAssignmentExpression) && a.Left is MemberAccessExpressionSyntax m && m.Name.Identifier.Text == eventName))
        {
            if (PageMethod(a.Right.ToString().Split('.').Last()) is { } h)
                yield return h;
        }
    }

    // ================= model / helpers =================

    string? VmKey(string clrName)
    {
        var p = _vm.Properties.FirstOrDefault(x => x.ClrName == clrName);
        return p?.Key;
    }

    void EnsureProp(string key, string def)
    {
        if (_vm.Properties.Any(p => p.Key == key))
            return;
        _vm.Properties.Add(new MauiStateProperty { ClrName = key, Key = key, TypeName = "int", TalkDSLDefault = def, SourceFile = _vm.FilePath });
    }

    void EnsurePopup()
    {
        foreach (var (key, def) in new[] { ("popupKind", "#none"), ("popupTitle", "''"), ("popupMessage", "''"), ("popupButton", "'OK'") })
            if (!_vm.Properties.Any(p => p.Key == key))
                _vm.Properties.Add(new MauiStateProperty { ClrName = key, Key = key, TypeName = "string", TalkDSLDefault = def, SourceFile = _vm.FilePath });
        if (!_vm.Commands.Any(c => c.MessageSymbol == "popupCancel"))
        {
            var cancel = new MauiCommandInfo { CommandName = "popupCancel", MessageSymbol = "popupCancel", MethodName = "popupCancel", SourceFile = _vm.FilePath };
            cancel.Operations.Add(new SetPropertyOp("popupKind", "#none"));
            _vm.Commands.Add(cancel);
        }
    }

    int _steps;
    string NextStep(string sym) => $"{sym}Step{++_steps}";

    ClassDeclarationSyntax? FindClass(string name) =>
        _classes.TryGetValue(name, out var list) ? list.FirstOrDefault() : null;

    string? ConstantValue(ExpressionSyntax e)
    {
        var parts = e.ToString().Split('.');
        if (parts.Length != 2 || FindClass(parts[0]) is not { } cls)
            return null;
        foreach (var m in cls.Members)
        {
            ExpressionSyntax? v = m switch
            {
                PropertyDeclarationSyntax p when p.Identifier.Text == parts[1] && p.Modifiers.Any(SyntaxKind.StaticKeyword) => p.ExpressionBody?.Expression ?? p.Initializer?.Value,
                FieldDeclarationSyntax f when f.Modifiers.Any(x => x.IsKind(SyntaxKind.ConstKeyword) || x.IsKind(SyntaxKind.StaticKeyword)) =>
                    f.Declaration.Variables.FirstOrDefault(x => x.Identifier.Text == parts[1])?.Initializer?.Value,
                _ => null
            };
            if (v is LiteralExpressionSyntax lit)
                return Literal(lit);
        }
        return null;
    }

    string? ConstantString(ExpressionSyntax e) => e switch
    {
        LiteralExpressionSyntax { Token.Value: string s } => s,
        _ => ConstantValue(e) is { } q && q.StartsWith('\'') ? q[1..^1].Replace("''", "'") : null
    };

    string? ConstantNumber(ExpressionSyntax e) => e switch
    {
        LiteralExpressionSyntax { Token.Value: IFormattable f } => f.ToString(null, CultureInfo.InvariantCulture),
        _ => ConstantValue(e) is { } v && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? v : null
    };

    static MauiXamlNode? FindRefreshView(MauiXamlNode? node)
    {
        MauiXamlNode? found = null;
        Walk(node, n => { if (found is null && n.ElementName == "RefreshView") found = n; });
        return found;
    }

    static MauiXamlNode? FindSelectionList(MauiXamlNode? node)
    {
        MauiXamlNode? found = null;
        Walk(node, n => { if (found is null && n.ElementName is "CollectionView" or "ListView" && n.Attributes.ContainsKey("SelectionChanged")) found = n; });
        return found;
    }

    static void Walk(MauiXamlNode? node, Action<MauiXamlNode> visit)
    {
        if (node is null) return;
        visit(node);
        foreach (var c in node.Children) Walk(c, visit);
    }

    static ExpressionSyntax Unwrap(ExpressionSyntax e)
    {
        while (true)
        {
            switch (e)
            {
                case AwaitExpressionSyntax a: e = a.Expression; continue;
                case ParenthesizedExpressionSyntax p: e = p.Expression; continue;
                case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } bang: e = bang.Operand; continue;
                case CastExpressionSyntax { Expression: PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } inner } c:
                    return c.WithExpression(inner.Operand);
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "ConfigureAwait" } ma }: e = ma.Expression; continue;
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "SafeFireAndForget" } sf }: e = sf.Expression; continue;
                default: return e;
            }
        }
    }

    static string Simple(TypeSyntax t) => t switch
    {
        NullableTypeSyntax n => Simple(n.ElementType),
        GenericNameSyntax g => g.Identifier.Text,
        QualifiedNameSyntax q => Simple(q.Right),
        SimpleNameSyntax s => s.Identifier.Text,
        PredefinedTypeSyntax p => p.Keyword.Text,
        _ => t.ToString()
    };

    static string Quote(string s) => "'" + s.Replace("'", "''") + "'";

    static string Trim(SyntaxNode n)
    {
        var s = n.ToString().ReplaceLineEndings(" ");
        return s.Length > 100 ? s[..97] + "..." : s;
    }

    void Info(SyntaxNode node, string subject, string message) =>
        _project.Diagnostics.Add(new MauiMigrationDiagnostic(MauiDiagnosticSeverity.Info, Rel(node), Line(node), subject, message));

    void Gap(SyntaxNode node, string subject, string message) =>
        _project.Diagnostics.Add(new MauiMigrationDiagnostic(MauiDiagnosticSeverity.Gap, Rel(node), Line(node), subject, message,
            "Port this logic by hand in Shared/*.st, or extend MauiServiceLowering.",
            new MauiGapSuggestion(MauiGapCategory.Other, $"\"C#: {Trim(node).Replace("\"", "'")}\"", message)));

    string Rel(SyntaxNode node) => Path.GetRelativePath(_project.RootDirectory, node.SyntaxTree.FilePath);

    static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
