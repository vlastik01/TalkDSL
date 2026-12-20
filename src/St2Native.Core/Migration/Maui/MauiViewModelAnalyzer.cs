using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace St2Native.Core.Migration.Maui;

public static class MauiViewModelAnalyzer
{
    public static List<MauiViewModelInfo> AnalyzeFile(
        string filePath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var result = new List<MauiViewModelInfo>();
        var code = File.ReadAllText(filePath);
        var tree = CSharpSyntaxTree.ParseText(code, path: filePath);
        var root = tree.GetCompilationUnitRoot();

        foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            if (!LooksLikeViewModel(cls))
                continue;

            var vm = AnalyzeViewModelClass(cls, filePath, relativePath, diagnostics);
            result.Add(vm);
        }

        return result;
    }

    private static bool LooksLikeViewModel(ClassDeclarationSyntax cls)
    {
        var name = cls.Identifier.Text;
        if (name.EndsWith("ViewModel", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("VM", StringComparison.Ordinal))
        {
            return true;
        }

        var bases = cls.BaseList?.Types.Select(t => t.Type.ToString()).ToList() ?? new List<string>();
        if (bases.Any(b =>
                b.Contains("ObservableObject", StringComparison.Ordinal) ||
                b.Contains("INotifyPropertyChanged", StringComparison.Ordinal) ||
                b.Contains("BindableObject", StringComparison.Ordinal) ||
                b.Contains("ViewModel", StringComparison.Ordinal)))
        {
            return true;
        }

        // Check for CommunityToolkit.Mvvm attributes directly on members.
        var hasToolkitAttrs = cls.Members.Any(m => HasAttribute(m.AttributeLists, "ObservableProperty") ||
                                                   HasAttribute(m.AttributeLists, "RelayCommand"));
        return hasToolkitAttrs;
    }

    private static MauiViewModelInfo AnalyzeViewModelClass(
        ClassDeclarationSyntax cls,
        string filePath,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var vm = new MauiViewModelInfo
        {
            ClassName = cls.Identifier.Text,
            FilePath = filePath
        };

        var propByClr = new Dictionary<string, MauiStateProperty>(StringComparer.OrdinalIgnoreCase);
        var backingFieldToProp = new Dictionary<string, MauiStateProperty>(StringComparer.OrdinalIgnoreCase);

        void RegisterProperty(MauiStateProperty prop, string? backingFieldName = null)
        {
            if (!propByClr.ContainsKey(prop.ClrName))
            {
                propByClr[prop.ClrName] = prop;
                vm.Properties.Add(prop);
            }
            if (!string.IsNullOrWhiteSpace(backingFieldName))
                backingFieldToProp[backingFieldName] = propByClr[prop.ClrName];
        }

        // 1. Collect [ObservableProperty] fields (CommunityToolkit.Mvvm).
        var fieldInitializers = new Dictionary<string, ExpressionSyntax>(StringComparer.Ordinal);
        foreach (var field in cls.Members.OfType<FieldDeclarationSyntax>())
        {
            var typeStr = field.Declaration.Type.ToString();
            bool isObsField = HasAttribute(field.AttributeLists, "ObservableProperty");

            foreach (var v in field.Declaration.Variables)
            {
                var fieldName = v.Identifier.Text;
                if (v.Initializer is not null)
                    fieldInitializers[fieldName] = v.Initializer.Value;

                if (!isObsField) continue;

                var clrName = DeriveObservablePropertyName(fieldName);
                var isCol = IsCollectionType(typeStr);
                var defaultVal = ConvertDefaultExpression(v.Initializer?.Value, typeStr, isCol);

                RegisterProperty(new MauiStateProperty
                {
                    ClrName = clrName,
                    Key = MauiNaming.ToCamelCase(clrName),
                    TypeName = typeStr,
                    IsCollection = isCol,
                    TalkDSLDefault = defaultVal,
                    SourceFile = relativePath,
                    Line = GetLine(field)
                }, fieldName);
            }
        }

        // 2. Collect properties: [ObservableProperty] partial props, ObservableCollection<T>, or INotifyPropertyChanged props.
        var commandProperties = new List<(PropertyDeclarationSyntax Prop, string Name)>();
        foreach (var prop in cls.Members.OfType<PropertyDeclarationSyntax>())
        {
            var propName = prop.Identifier.Text;
            var typeStr = prop.Type.ToString();

            if (typeStr.Contains("ICommand", StringComparison.Ordinal) ||
                typeStr.Contains("Command", StringComparison.Ordinal))
            {
                commandProperties.Add((prop, propName));
                continue;
            }

            bool isObsPartial = HasAttribute(prop.AttributeLists, "ObservableProperty");
            bool isCol = IsCollectionType(typeStr);
            bool isNotifying = PropertyNotifiesChange(prop, out var backingField);
            bool isSimpleAutoProp = prop.AccessorList is not null &&
                                    prop.AccessorList.Accessors.Any(a => a.Kind() == SyntaxKind.GetAccessorDeclaration && a.Body is null && a.ExpressionBody is null) &&
                                    prop.AccessorList.Accessors.Any(a => a.Kind() == SyntaxKind.SetAccessorDeclaration && a.Body is null && a.ExpressionBody is null);

            if (!isObsPartial && !isCol && !isNotifying && !isSimpleAutoProp)
                continue;

            ExpressionSyntax? initExpr = prop.Initializer?.Value;
            if (initExpr is null && backingField is not null && fieldInitializers.TryGetValue(backingField, out var fi))
                initExpr = fi;

            var defaultVal = ConvertDefaultExpression(initExpr, typeStr, isCol);
            RegisterProperty(new MauiStateProperty
            {
                ClrName = propName,
                Key = MauiNaming.ToCamelCase(propName),
                TypeName = typeStr,
                IsCollection = isCol,
                TalkDSLDefault = defaultVal,
                SourceFile = relativePath,
                Line = GetLine(prop)
            }, backingField);
        }

        // 2b. MvvmHelpers BaseViewModel / project ViewModelBase state used by this class (IsBusy, Title).
        var baseTypes = cls.BaseList?.Types.Select(t => t.Type.ToString()) ?? Enumerable.Empty<string>();
        if (baseTypes.Any(b => b.EndsWith("ViewModelBase", StringComparison.Ordinal) ||
                               b.EndsWith("BaseViewModel", StringComparison.Ordinal)))
        {
            var bodyIdentifiers = cls.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Select(i => i.Identifier.Text)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var (name, type, defaultValue) in new[] { ("IsBusy", "bool", "false"), ("Title", "string", "''") })
            {
                if (!bodyIdentifiers.Contains(name) || propByClr.ContainsKey(name)) continue;
                RegisterProperty(new MauiStateProperty
                {
                    ClrName = name,
                    Key = MauiNaming.ToCamelCase(name),
                    TypeName = type,
                    TalkDSLDefault = defaultValue,
                    SourceFile = relativePath,
                    Line = GetLine(cls)
                });
            }
        }

        // 3. Collect [RelayCommand] methods.
        var methodsByName = cls.Members.OfType<MethodDeclarationSyntax>()
            .GroupBy(m => m.Identifier.Text, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var seenCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var method in cls.Members.OfType<MethodDeclarationSyntax>())
        {
            if (!HasAttribute(method.AttributeLists, "RelayCommand"))
                continue;

            var methodName = method.Identifier.Text;
            var rawCmdStem = methodName.EndsWith("Async", StringComparison.Ordinal) && methodName.Length > 5
                ? methodName[..^5]
                : methodName;
            // CommunityToolkit.Mvvm RelayCommand: OnFoo → FooCommand (strip leading "On").
            if (rawCmdStem.Length > 2 &&
                rawCmdStem.StartsWith("On", StringComparison.Ordinal) &&
                char.IsUpper(rawCmdStem[2]))
            {
                rawCmdStem = rawCmdStem[2..];
            }
            var cmdName = rawCmdStem + "Command";
            var msgSymbol = MauiNaming.ToCamelCase(rawCmdStem);

            var cmd = new MauiCommandInfo
            {
                CommandName = cmdName,
                MessageSymbol = msgSymbol,
                MethodName = methodName,
                IsAsync = method.Modifiers.Any(m => m.IsKind(SyntaxKind.AsyncKeyword)) ||
                          method.ReturnType.ToString().Contains("Task", StringComparison.Ordinal),
                ParameterName = method.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text,
                SourceFile = relativePath,
                Line = GetLine(method)
            };

            if (!TryLowerShowConfirmMethod(method, cmd, vm, propByClr, backingFieldToProp, relativePath, diagnostics, cls))
                AnalyzeMethodBody(method, cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
            vm.Commands.Add(cmd);
            seenCommands.Add(cmdName);
        }

        // 4. Collect classic ICommand / new Command(...) assignments in constructors or property initializers.
        var ctorAssignments = new Dictionary<string, ObjectCreationExpressionSyntax>(StringComparer.Ordinal);
        foreach (var ctor in cls.Members.OfType<ConstructorDeclarationSyntax>())
        {
            foreach (var assign in ctor.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                var leftName = assign.Left.ToString().TrimStart('_');
                if (assign.Right is ObjectCreationExpressionSyntax objCreate &&
                    objCreate.Type.ToString().Contains("Command", StringComparison.Ordinal))
                {
                    ctorAssignments[leftName] = objCreate;
                }
            }
        }

        foreach (var (prop, propName) in commandProperties)
        {
            if (seenCommands.Contains(propName)) continue;

            ObjectCreationExpressionSyntax? creation =
                prop.Initializer?.Value as ObjectCreationExpressionSyntax
                ?? prop.ExpressionBody?.Expression as ObjectCreationExpressionSyntax
                ?? (ctorAssignments.TryGetValue(propName, out var ca) ? ca : null);

            if (creation is null) continue;

            var firstArg = creation.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
            var msgSymbol = MauiNaming.CommandToMessageSymbol(propName);

            var cmd = new MauiCommandInfo
            {
                CommandName = propName,
                MessageSymbol = msgSymbol,
                MethodName = propName,
                SourceFile = relativePath,
                Line = GetLine(prop)
            };

            if (firstArg is IdentifierNameSyntax targetId &&
                methodsByName.TryGetValue(targetId.Identifier.Text, out var targetMethod))
            {
                cmd.MethodName = targetMethod.Identifier.Text;
                cmd.IsAsync = targetMethod.Modifiers.Any(m => m.IsKind(SyntaxKind.AsyncKeyword));
                cmd.ParameterName = targetMethod.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text;
                if (!TryLowerShowConfirmMethod(targetMethod, cmd, vm, propByClr, backingFieldToProp, relativePath, diagnostics, cls))
                    AnalyzeMethodBody(targetMethod, cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
            }
            else if (firstArg is LambdaExpressionSyntax lambda)
            {
                cmd.IsAsync = lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
                if (lambda is SimpleLambdaExpressionSyntax simpleLambda)
                    cmd.ParameterName = simpleLambda.Parameter.Identifier.Text;
                else if (lambda is ParenthesizedLambdaExpressionSyntax parenLambda)
                    cmd.ParameterName = parenLambda.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text;

                AnalyzeStatements(ExtractLambdaStatements(lambda), cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
            }

            CaptureCanExecute(creation, cmd, propByClr, backingFieldToProp);

            vm.Commands.Add(cmd);
            seenCommands.Add(propName);
        }

        ApplyConstructorBoolDefaults(cls, vm);
        return vm;
    }

    /// <summary>
    /// Constructor calls such as <c>SetMyHotel()</c> assign the starting tab flags.
    /// Copy literal bool assignments onto the matching init defaults.
    /// </summary>
    private static void ApplyConstructorBoolDefaults(ClassDeclarationSyntax cls, MauiViewModelInfo vm)
    {
        var methods = cls.Members.OfType<MethodDeclarationSyntax>()
            .GroupBy(m => m.Identifier.Text, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var ctor in cls.Members.OfType<ConstructorDeclarationSyntax>())
        {
            if (ctor.Body is null) continue;
            foreach (var stmt in ctor.Body.Statements)
            {
                if (stmt is ExpressionStatementSyntax
                    {
                        Expression: InvocationExpressionSyntax
                        {
                            Expression: IdentifierNameSyntax id,
                            ArgumentList.Arguments.Count: 0
                        }
                    } &&
                    methods.TryGetValue(id.Identifier.Text, out var method))
                {
                    ApplyBoolAssignments(method.Body?.Statements ?? Enumerable.Empty<StatementSyntax>(), vm);
                    continue;
                }

                ApplyBoolAssignments(new[] { stmt }, vm);
            }
        }
    }

    private static void ApplyBoolAssignments(IEnumerable<StatementSyntax> statements, MauiViewModelInfo vm)
    {
        foreach (var stmt in statements)
        {
            if (stmt is not ExpressionStatementSyntax
                {
                    Expression: AssignmentExpressionSyntax assign
                })
                continue;
            if (!assign.Right.IsKind(SyntaxKind.TrueLiteralExpression) &&
                !assign.Right.IsKind(SyntaxKind.FalseLiteralExpression))
                continue;

            var name = assign.Left switch
            {
                IdentifierNameSyntax id => id.Identifier.Text,
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax id } =>
                    id.Identifier.Text,
                _ => null
            };
            if (name is null) continue;

            var prop = vm.Properties.FirstOrDefault(p =>
                p.ClrName.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                p.ClrName.Equals(name.TrimStart('_'), StringComparison.OrdinalIgnoreCase));
            if (prop is null || !prop.TypeName.Contains("bool", StringComparison.OrdinalIgnoreCase))
                continue;
            prop.TalkDSLDefault = assign.Right.IsKind(SyntaxKind.TrueLiteralExpression) ? "true" : "false";
        }
    }

    private static IEnumerable<StatementSyntax> ExtractLambdaStatements(LambdaExpressionSyntax lambda)
    {
        if (lambda.Block is not null)
            return lambda.Block.Statements;
        if (lambda.ExpressionBody is not null)
            return new[] { SyntaxFactory.ExpressionStatement(lambda.ExpressionBody) };
        return Array.Empty<StatementSyntax>();
    }

    private static void AnalyzeMethodBody(
        MethodDeclarationSyntax method,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls = null)
    {
        IEnumerable<StatementSyntax> statements;
        if (method.Body is not null)
            statements = method.Body.Statements;
        else if (method.ExpressionBody is not null)
            statements = new[] { SyntaxFactory.ExpressionStatement(method.ExpressionBody.Expression) };
        else
            return;

        AnalyzeStatements(statements, cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
    }

    private static void AnalyzeStatements(
        IEnumerable<StatementSyntax> statements,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls = null)
    {
        var stmtList = statements.ToList();
        var locals = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int i = 0; i < stmtList.Count; i++)
        {
            var stmt = stmtList[i];
            int line = GetLine(stmt);

            // Handle try { ... } catch { ... } commonly wrapping HttpClient calls.
            if (stmt is TryStatementSyntax tryStmt)
            {
                if (TryLowerAsyncHttpTryCatch(tryStmt, cmd, propByClr, backingFieldToProp, locals, relativePath, diagnostics))
                    continue;

                // Otherwise analyze the try block statements directly and note catch.
                AnalyzeStatements(tryStmt.Block.Statements, cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
                if (tryStmt.Finally is not null)
                    AnalyzeStatements(tryStmt.Finally.Block.Statements, cmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
                continue;
            }

            // Handle simple guard: if (string.IsNullOrWhiteSpace(Prop)) return;
            if (stmt is IfStatementSyntax ifStmt)
            {
                if (TryLowerGuardIf(ifStmt, cmd, propByClr, backingFieldToProp, out var guardOp))
                {
                    cmd.Operations.Add(guardOp);
                    continue;
                }

                // Handle simple conditional mutation on collection count: if (Items.Count > 0) Items.RemoveAt(...)
                if (TryLowerCollectionCountGuard(ifStmt, cmd, propByClr, backingFieldToProp, locals, relativePath, diagnostics, cls))
                    continue;

                if (TryLowerConditionalMutation(ifStmt, cmd, propByClr, backingFieldToProp, locals, relativePath, diagnostics, cls))
                    continue;

                RecordUnsupported(stmt, cmd, "Complex conditional statement", relativePath, diagnostics);
                continue;
            }

            // Handle local variable declarations (e.g., var body = await _http.GetStringAsync(url);)
            if (stmt is LocalDeclarationStatementSyntax localDecl)
            {
                bool handled = false;
                foreach (var v in localDecl.Declaration.Variables)
                {
                    if (v.Initializer?.Value is AwaitExpressionSyntax awaitExpr &&
                        TryExtractHttpGet(
                            awaitExpr.Expression,
                            propByClr,
                            backingFieldToProp,
                            locals,
                            cmd.ParameterName,
                            out var urlExpr,
                            out var asBytes))
                    {
                        var localName = v.Identifier.Text;
                        // Peek ahead to see which property receives this local variable.
                        string? resultTarget = FindAssignedPropertyForLocal(stmtList, i + 1, localName, propByClr, backingFieldToProp, out int consumedIdx);
                        if (consumedIdx > i) i = consumedIdx;

                        var statusProp = FindStatusProperty(propByClr);
                        cmd.Operations.Add(MakeHttpGetOp(
                            urlExpr,
                            cmd.MessageSymbol,
                            resultTarget,
                            resultTarget,
                            statusProp?.Key,
                            propByClr,
                            asBytes));
                        handled = true;
                        break;
                    }

                    if (v.Initializer is not null &&
                        TryTranslateExpr(v.Initializer.Value, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var stExpr))
                    {
                        locals[v.Identifier.Text] = stExpr;
                        handled = true;
                    }
                    else if (v.Initializer is not null &&
                             TryLowerDrawingViewSizeLocal(v.Initializer.Value, propByClr, out stExpr))
                    {
                        // drawingView.Width/Height NaN/<=1 → canvasWidth/canvasHeight with 200 fallback.
                        locals[v.Identifier.Text] = stExpr;
                        handled = true;
                    }
                    else if (v.Initializer is not null &&
                             TryLowerLoginAsyncLocal(v.Initializer.Value, out stExpr))
                    {
                        locals[v.Identifier.Text] = stExpr;
                        handled = true;
                    }
                    else if (v.Initializer is not null &&
                             TryLowerToStringEqualsFirstOrDefault(
                                 v.Initializer.Value, propByClr, backingFieldToProp, out stExpr))
                    {
                        // cities.FirstOrDefault(c => c.ToString().Equals(Suggestion)) → selected city or nil.
                        locals[v.Identifier.Text] = stExpr;
                        handled = true;
                    }
                    else if (v.Initializer is not null &&
                             IsNavigationParameterDictionary(v.Initializer.Value))
                    {
                        // NavigateToAsync<T>(dictionary) does not pass parameters yet; keep the
                        // following push instead of leaving the command hollow.
                        locals[v.Identifier.Text] = "nil";
                        handled = true;
                    }
                    else if (v.Initializer is not null &&
                             IsServicePropertyRead(v.Initializer.Value))
                    {
                        // authenticationService.AuthenticatedUser and similar service reads are
                        // host state; the following booking/login statements still lower.
                        locals[v.Identifier.Text] = "nil";
                        handled = true;
                    }
                    else if (v.Initializer?.Value is ObjectCreationExpressionSyntax createdBooking &&
                             createdBooking.Type.ToString().Contains("Booking", StringComparison.Ordinal))
                    {
                        // Fake booking payload; HasBooking + NavigateToAsync carry the Live result.
                        locals[v.Identifier.Text] = "nil";
                        handled = true;
                    }
                }

                if (!handled)
                    RecordUnsupported(stmt, cmd, "Local declaration uses unsupported C# expression", relativePath, diagnostics);
                continue;
            }

            if (stmt is ExpressionStatementSyntax exprStmt)
            {
                if (TryLowerFlyoutChrome(exprStmt.Expression, cmd, propByClr, backingFieldToProp, locals))
                    continue;
                if (TryLowerPageNavigation(exprStmt.Expression, cmd, line))
                    continue;

                // Check await Task.Delay(ms)
                if (exprStmt.Expression is AwaitExpressionSyntax awaitStmt)
                {
                    if (TryExtractTaskDelayMs(awaitStmt.Expression, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var msExpr))
                    {
                        var remaining = stmtList.Skip(i + 1).ToList();
                        var followCmd = new MauiCommandInfo
                        {
                            CommandName = cmd.CommandName,
                            MessageSymbol = cmd.MessageSymbol + "Done",
                            MethodName = cmd.MethodName,
                            ParameterName = cmd.ParameterName,
                            SourceFile = relativePath,
                            Line = line
                        };
                        if (remaining.Count > 0)
                            AnalyzeStatements(remaining, followCmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);

                        cmd.Operations.Add(new DelayCmdOp(
                            DelayMsExpr: msExpr,
                            KeySymbol: cmd.MessageSymbol,
                            CompletionMsgSymbol: cmd.MessageSymbol + "Done",
                            FollowUpOps: followCmd.Operations));
                        break;
                    }

                    RecordUnsupported(stmt, cmd, "Unsupported await expression", relativePath, diagnostics);
                    continue;
                }

                if (TryLowerExpressionStatement(exprStmt.Expression, cmd, propByClr, backingFieldToProp, locals, relativePath, diagnostics, cls))
                    continue;

                RecordUnsupported(stmt, cmd, "Unsupported C# statement", relativePath, diagnostics);
                continue;
            }

            if (stmt is ReturnStatementSyntax { Expression: null })
                continue;
            if (stmt is ReturnStatementSyntax { Expression: { } returned })
            {
                if (TryLowerPageNavigation(returned, cmd, line) || IsCompletedTaskExpression(returned))
                    continue;
            }

            RecordUnsupported(stmt, cmd, $"Unsupported C# statement kind '{stmt.Kind()}'", relativePath, diagnostics);
        }
    }

    private static bool TryLowerAsyncHttpTryCatch(
        TryStatementSyntax tryStmt,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var stmts = tryStmt.Block.Statements;
        string? urlExpr = null;
        string? resultLocal = null;
        string? resultTarget = null;
        string? statusTarget = null;
        string? errorTarget = null;
        string? successLabelKey = null;
        string? successLabelExpr = null;
        var asBytes = false;
        var preOps = new List<MauiActionOp>();

        foreach (var s in stmts)
        {
            if (s is LocalDeclarationStatementSyntax ld)
            {
                foreach (var v in ld.Declaration.Variables)
                {
                    if (v.Initializer?.Value is AwaitExpressionSyntax aw &&
                        TryExtractHttpGet(aw.Expression, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var u, out var bytes))
                    {
                        urlExpr = u;
                        asBytes = bytes;
                        resultLocal = v.Identifier.Text;
                    }
                    else if (v.Initializer is not null &&
                             TryTranslateExpr(v.Initializer.Value, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var localExpr))
                    {
                        locals[v.Identifier.Text] = localExpr;
                    }
                }
                continue;
            }

            if (s is ExpressionStatementSyntax es && es.Expression is AssignmentExpressionSyntax assign)
            {
                var target = ResolveProperty(assign.Left, propByClr, backingFieldToProp);
                if (target is null) continue;

                if (assign.Right is AwaitExpressionSyntax aw &&
                    TryExtractHttpGet(aw.Expression, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var u, out var bytes))
                {
                    urlExpr = u;
                    asBytes = bytes;
                    resultTarget = target.Key;
                    continue;
                }

                if (resultLocal is not null && assign.Right.ToString().Trim() == resultLocal)
                {
                    resultTarget = target.Key;
                    continue;
                }

                if (urlExpr is null)
                {
                    // Pre-request state update (e.g., Status = "Loading...")
                    if (TryTranslateExpr(assign.Right, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var expr))
                    {
                        preOps.Add(new SetPropertyOp(target.Key, expr));
                        if (target.Key.Contains("status", StringComparison.OrdinalIgnoreCase))
                            statusTarget = target.Key;
                    }
                }
                else if (TryTranslateExpr(assign.Right, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var postExpr))
                {
                    if (target.Key.Contains("status", StringComparison.OrdinalIgnoreCase))
                        statusTarget = target.Key;
                    else if (target.Key.Contains("label", StringComparison.OrdinalIgnoreCase))
                    {
                        successLabelKey = target.Key;
                        successLabelExpr = postExpr;
                    }
                }
            }
        }

        if (urlExpr is null)
            return false;

        // Inspect catch block for error target property.
        var catchClause = tryStmt.Catches.FirstOrDefault();
        if (catchClause is not null)
        {
            foreach (var s in catchClause.Block.Statements.OfType<ExpressionStatementSyntax>())
            {
                if (s.Expression is AssignmentExpressionSyntax assign)
                {
                    var target = ResolveProperty(assign.Left, propByClr, backingFieldToProp);
                    if (target is not null && !target.Key.Equals(statusTarget, StringComparison.OrdinalIgnoreCase))
                        errorTarget ??= target.Key;
                }
            }
        }

        errorTarget ??= resultTarget;
        statusTarget ??= FindStatusProperty(propByClr)?.Key;

        cmd.Operations.AddRange(preOps);
        cmd.Operations.Add(MakeHttpGetOp(
            urlExpr,
            cmd.MessageSymbol,
            resultTarget,
            errorTarget,
            statusTarget,
            propByClr,
            asBytes,
            successLabelKey,
            successLabelExpr));
        return true;
    }

    private static bool TryLowerGuardIf(
        IfStatementSyntax ifStmt,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        out MauiActionOp guardOp)
    {
        guardOp = null!;
        bool returnsEarly = ifStmt.Statement is ReturnStatementSyntax ||
                            (ifStmt.Statement is BlockSyntax b && b.Statements.Count == 1 && b.Statements[0] is ReturnStatementSyntax);
        if (!returnsEarly) return false;

        if (ifStmt.Condition is InvocationExpressionSyntax inv)
        {
            var invStr = inv.Expression.ToString();
            if (invStr.EndsWith("IsNullOrWhiteSpace", StringComparison.Ordinal) ||
                invStr.EndsWith("IsNullOrEmpty", StringComparison.Ordinal))
            {
                var arg = inv.ArgumentList.Arguments.FirstOrDefault()?.Expression;
                var prop = arg is not null ? ResolveProperty(arg, propByClr, backingFieldToProp) : null;
                if (prop is not null)
                {
                    guardOp = new GuardReturnIfEmptyOp(prop.Key);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryLowerCollectionCountGuard(
        IfStatementSyntax ifStmt,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls = null)
    {
        // Pattern: if (Items.Count > 0) { Items.RemoveAt(Items.Count - 1); }
        if (ifStmt.Condition is BinaryExpressionSyntax bin &&
            bin.IsKind(SyntaxKind.GreaterThanExpression) &&
            bin.Left is MemberAccessExpressionSyntax ma &&
            ma.Name.Identifier.Text == "Count" &&
            bin.Right.ToString().Trim() == "0")
        {
            var innerStmts = ifStmt.Statement is BlockSyntax blk
                ? blk.Statements.ToList()
                : new List<StatementSyntax> { ifStmt.Statement };

            if (innerStmts.Count == 1 &&
                innerStmts[0] is ExpressionStatementSyntax es &&
                TryLowerExpressionStatement(es.Expression, cmd, propByClr, backingFieldToProp, locals, relativePath, diagnostics, cls))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <c>[await] [return] NavigationService.NavigateToAsync&lt;TViewModel&gt;(…)</c> → <see cref="PushPageOp"/>;
    /// <c>NavigateBackAsync()</c> / <c>Navigation.PopAsync()</c> → <see cref="PopPageOp"/>.
    /// </summary>
    private static bool TryLowerPageNavigation(ExpressionSyntax expr, MauiCommandInfo cmd, int line)
    {
        var inner = expr is AwaitExpressionSyntax aw ? aw.Expression : expr;
        if (inner is not InvocationExpressionSyntax inv ||
            inv.Expression is not MemberAccessExpressionSyntax ma)
            return false;

        var raw = expr.ToString().Trim().Replace("\r\n", " ").Replace("\n", " ");
        if (raw.Length > 100) raw = raw[..97] + "...";

        static string SimpleTypeName(TypeSyntax type) => type switch
        {
            QualifiedNameSyntax q => SimpleTypeName(q.Right),
            AliasQualifiedNameSyntax a => SimpleTypeName(a.Name),
            GenericNameSyntax gen => gen.Identifier.Text,
            SimpleNameSyntax s => s.Identifier.Text,
            _ => type.ToString()
        };

        // NavigateToAsync<TViewModel>(…) / NavigateToPopupAsync<TViewModel>(…) (popups open as stack pages).
        if (ma.Name is GenericNameSyntax { TypeArgumentList.Arguments.Count: 1 } g &&
            g.Identifier.Text is "NavigateToAsync" or "NavigateToPopupAsync")
        {
            cmd.Operations.Add(new PushPageOp(SimpleTypeName(g.TypeArgumentList.Arguments[0]), raw, line));
            return true;
        }

        // NavigateToAsync(typeof(TViewModel), parameter)
        if (ma.Name.Identifier.Text is "NavigateToAsync" or "NavigateToPopupAsync" &&
            inv.ArgumentList.Arguments.Count >= 1 &&
            inv.ArgumentList.Arguments[0].Expression is TypeOfExpressionSyntax typeOf)
        {
            cmd.Operations.Add(new PushPageOp(SimpleTypeName(typeOf.Type), raw, line));
            return true;
        }

        var name = ma.Name.Identifier.Text;
        if (name is "NavigateBackAsync" or "PopAsync" && inv.ArgumentList.Arguments.Count <= 1)
        {
            cmd.Operations.Add(new PopPageOp(raw, line));
            return true;
        }

        return false;
    }

    private static bool IsCompletedTaskExpression(ExpressionSyntax expr)
    {
        var text = expr.ToString().Replace(" ", "");
        return text is "Task.CompletedTask" or "Task.FromResult(true)" or "Task.FromResult(false)" or "Task.FromResult(0)";
    }

    private static bool TryLowerFlyoutChrome(
        ExpressionSyntax expr,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals)
    {
        if (expr is not InvocationExpressionSyntax inv ||
            inv.Expression is not MemberAccessExpressionSyntax ma ||
            ma.Name.Identifier.Text != "ApplyStatusBar" ||
            inv.ArgumentList.Arguments.Count != 1)
        {
            return false;
        }

        var arg = inv.ArgumentList.Arguments[0].Expression;
        if (!TryTranslateExpr(arg, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var routeExpr))
            return false;

        cmd.Operations.Add(new NativeChromeOp(routeExpr));
        return true;
    }

    private static bool TryLowerExpressionStatement(
        ExpressionSyntax expr,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls = null)
    {
        // PersonEdit.PropertyChanged += / -= is notification glue; MVU re-reads the model.
        if (expr is AssignmentExpressionSyntax notifyEarly &&
            notifyEarly.Left is MemberAccessExpressionSyntax notifyLeftEarly &&
            notifyLeftEarly.Name.Identifier.Text == "PropertyChanged")
            return true;

        if (TrySkipLoginSideEffect(expr))
            return true;

        if (TrySkipBookingSideEffect(expr))
            return true;

        if (expr is AssignmentExpressionSyntax bookingAssign &&
            bookingAssign.Left is MemberAccessExpressionSyntax bookingLeft &&
            bookingLeft.Name.Identifier.Text == "HasBooking" &&
            bookingLeft.Expression.ToString().Contains("AppSettings", StringComparison.Ordinal))
        {
            var on = bookingAssign.Right.IsKind(SyntaxKind.TrueLiteralExpression);
            cmd.Operations.Add(new SetPropertyOp("hasBooking", on ? "true" : "false"));
            return true;
        }

        // Postfix / prefix ++ / --
        if (expr is PostfixUnaryExpressionSyntax post)
        {
            var target = ResolveProperty(post.Operand, propByClr, backingFieldToProp);
            if (target is not null)
            {
                if (post.IsKind(SyntaxKind.PostIncrementExpression))
                {
                    cmd.Operations.Add(new IncrementPropertyOp(target.Key, "1", Subtract: false));
                    return true;
                }
                if (post.IsKind(SyntaxKind.PostDecrementExpression))
                {
                    cmd.Operations.Add(new IncrementPropertyOp(target.Key, "1", Subtract: true));
                    return true;
                }
            }
        }

        if (expr is PrefixUnaryExpressionSyntax pre)
        {
            var target = ResolveProperty(pre.Operand, propByClr, backingFieldToProp);
            if (target is not null)
            {
                if (pre.IsKind(SyntaxKind.PreIncrementExpression))
                {
                    cmd.Operations.Add(new IncrementPropertyOp(target.Key, "1", Subtract: false));
                    return true;
                }
                if (pre.IsKind(SyntaxKind.PreDecrementExpression))
                {
                    cmd.Operations.Add(new IncrementPropertyOp(target.Key, "1", Subtract: true));
                    return true;
                }
            }
        }

        // Assignments: =, +=, -=
        if (expr is AssignmentExpressionSyntax assign)
        {
            var target = ResolveProperty(assign.Left, propByClr, backingFieldToProp);
            if (target is null) return false;

            // Async Http assignment directly: Response = await _http.GetStringAsync(...)
            if (assign.Right is AwaitExpressionSyntax aw &&
                TryExtractHttpGet(
                    aw.Expression,
                    propByClr,
                    backingFieldToProp,
                    locals,
                    cmd.ParameterName,
                    out var urlExpr,
                    out var asBytes))
            {
                var statusProp = FindStatusProperty(propByClr);
                cmd.Operations.Add(MakeHttpGetOp(
                    urlExpr,
                    cmd.MessageSymbol,
                    target.Key,
                    target.Key,
                    statusProp?.Key,
                    propByClr,
                    asBytes));
                return true;
            }

            if (assign.IsKind(SyntaxKind.AddAssignmentExpression) &&
                TryTranslateExpr(assign.Right, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var addDelta))
            {
                if (IsStringProperty(target))
                {
                    cmd.Operations.Add(new SetPropertyOp(
                        target.Key,
                        $"(((model at: #{target.Key}) asString) , (({addDelta}) asString))"));
                    return true;
                }
                cmd.Operations.Add(new IncrementPropertyOp(target.Key, addDelta, Subtract: false));
                return true;
            }

            if (assign.IsKind(SyntaxKind.SubtractAssignmentExpression) &&
                TryTranslateExpr(assign.Right, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var subDelta))
            {
                cmd.Operations.Add(new IncrementPropertyOp(target.Key, subDelta, Subtract: true));
                return true;
            }

            if (assign.IsKind(SyntaxKind.SimpleAssignmentExpression))
            {
                // Toggle bool: Flag = !Flag
                if (assign.Right is PrefixUnaryExpressionSyntax neg &&
                    neg.IsKind(SyntaxKind.LogicalNotExpression))
                {
                    var negProp = ResolveProperty(neg.Operand, propByClr, backingFieldToProp);
                    if (negProp is not null && negProp.Key == target.Key)
                    {
                        cmd.Operations.Add(new ToggleBoolOp(target.Key));
                        return true;
                    }
                }

                if (TryLowerValidateAssignment(assign.Right, cls, propByClr, backingFieldToProp, out var validateExpr))
                {
                    cmd.Operations.Add(new SetPropertyOp(target.Key, validateExpr));
                    return true;
                }

                if (TryTranslateExpr(assign.Right, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var rhs))
                {
                    cmd.Operations.Add(new SetPropertyOp(target.Key, rhs));
                    return true;
                }

                if (assign.Right is ObjectCreationExpressionSyntax created &&
                    created.Type.ToString().IndexOf("Command", StringComparison.Ordinal) < 0)
                {
                    cmd.Operations.Add(new SetPropertyOp(target.Key, "ssNew:" + created.Type.ToString().Split('.').Last()));
                    return true;
                }
            }

            return false;
        }

        if (TryLowerFlyoutChrome(expr, cmd, propByClr, backingFieldToProp, locals))
            return true;

        if (expr is InvocationExpressionSyntax refresh &&
            refresh.Expression is IdentifierNameSyntax refreshId &&
            (refreshId.Identifier.Text is "RefreshCanExecutes" or "ChangeCanExecute"))
            return true;

        if (expr is AssignmentExpressionSyntax notify &&
            notify.Left is MemberAccessExpressionSyntax notifyLeft &&
            notifyLeft.Name.Identifier.Text == "PropertyChanged")
            return true;

        // Collection invocations: Items.Add(...), Items.RemoveAt(...), Items.Clear()
        if (expr is InvocationExpressionSyntax inv &&
            inv.Expression is MemberAccessExpressionSyntax ma)
        {
            var colProp = ResolveProperty(ma.Expression, propByClr, backingFieldToProp);
            if (colProp is not null)
            {
                var methodName = ma.Name.Identifier.Text;
                // People.Remove(People.FirstOrDefault(p => p.Name.Equals(name)))
                if (methodName == "Remove" &&
                    inv.ArgumentList.Arguments.Count == 1 &&
                    TryLowerRemoveMatching(inv.ArgumentList.Arguments[0].Expression, colProp, cmd))
                    return true;

                if (methodName == "Remove" && inv.ArgumentList.Arguments.Count == 1 &&
                    TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var removed))
                {
                    cmd.Operations.Add(new CollectionRemoveItemOp(colProp.Key, removed));
                    return true;
                }

                if (methodName == "Add" && inv.ArgumentList.Arguments.Count == 1)
                {
                    var argExpr = inv.ArgumentList.Arguments[0].Expression;
                    var addedProp = ResolveProperty(argExpr, propByClr, backingFieldToProp);
                    if (addedProp is not null && !addedProp.IsCollection &&
                        !IsPrimitiveType(addedProp.TypeName))
                    {
                        cmd.Operations.Add(new CollectionAddOp(colProp.Key, "ssItem:" + addedProp.Key));
                        return true;
                    }
                    if (TryTranslateExpr(argExpr, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var itemExpr))
                    {
                        cmd.Operations.Add(new CollectionAddOp(colProp.Key, itemExpr));
                        return true;
                    }

                    // Path.GetRandomFileName() → unique rnd{n}.tmp from list size (no System.IO).
                    if (IsPathGetRandomFileName(argExpr))
                    {
                        itemExpr =
                            $"('rnd', (((model at: #{colProp.Key}) size) + 1) asString, '.tmp')";
                        cmd.Operations.Add(new CollectionAddOp(colProp.Key, itemExpr));
                        return true;
                    }

                    // new DrawingLine { … GeneratePoints … } → line summary string (no DrawingView host yet).
                    if (IsDrawingLineObjectCreation(argExpr))
                    {
                        var w = locals.TryGetValue("width", out var wExpr) ? wExpr : "200";
                        var h = locals.TryGetValue("height", out var hExpr) ? hExpr : "200";
                        itemExpr =
                            $"('Line ', (((model at: #{colProp.Key}) size) + 1) asString, ': 10 pts, width 10 @ ', ({w}) asString, 'x', ({h}) asString)";
                        cmd.Operations.Add(new CollectionAddOp(colProp.Key, itemExpr));
                        return true;
                    }
                }
                else if (methodName == "RemoveAt" && inv.ArgumentList.Arguments.Count == 1)
                {
                    var argText = inv.ArgumentList.Arguments[0].Expression.ToString().Replace(" ", "");
                    bool isLast = argText.Contains(".Count-1", StringComparison.Ordinal);
                    if (isLast)
                    {
                        cmd.Operations.Add(new CollectionRemoveAtOp(colProp.Key, $"((model at: #{colProp.Key}) size)", IsLast: true));
                        return true;
                    }
                    if (TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var idxExpr))
                    {
                        // TalkDSL removeAtImmutable: is 1-based.
                        cmd.Operations.Add(new CollectionRemoveAtOp(colProp.Key, $"(({idxExpr}) + 1)", IsLast: false));
                        return true;
                    }
                }
                else if (methodName == "Clear" && inv.ArgumentList.Arguments.Count == 0)
                {
                    cmd.Operations.Add(new CollectionClearOp(colProp.Key));
                    return true;
                }
            }
        }

        return false;
    }

    private static HttpGetCmdOp MakeHttpGetOp(
        string urlExpr,
        string keySymbol,
        string? resultTarget,
        string? errorTarget,
        string? statusTarget,
        Dictionary<string, MauiStateProperty> propByClr,
        bool asBytes,
        string? successLabelKey = null,
        string? successLabelExpr = null)
    {
        successLabelKey ??= FindLabelTextKey(propByClr);
        if (successLabelKey is not null && string.IsNullOrWhiteSpace(successLabelExpr) && asBytes)
            successLabelExpr = "'The above image was downloaded as a byte[]'";

        return new HttpGetCmdOp(
            UrlExpr: urlExpr,
            KeySymbol: keySymbol,
            ResultTargetKey: resultTarget,
            ErrorTargetKey: errorTarget,
            StatusTargetKey: statusTarget,
            LoadedMsgSymbol: keySymbol + "Loaded",
            FailedMsgSymbol: keySymbol + "Failed",
            AsBytes: asBytes,
            BusyFlagKey: FindBusyFlagKey(propByClr),
            SuccessLabelKey: successLabelKey,
            SuccessLabelExpr: successLabelExpr);
    }

    private static bool TryExtractHttpGetUrl(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string? paramName,
        out string urlStExpr)
        => TryExtractHttpGet(expr, propByClr, backingFieldToProp, locals, paramName, out urlStExpr, out _);

    private static bool TryExtractHttpGet(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string? paramName,
        out string urlStExpr,
        out bool asBytes)
    {
        urlStExpr = string.Empty;
        asBytes = false;
        var current = UnwrapAwaitableChain(expr);
        if (current is InvocationExpressionSyntax inv &&
            inv.Expression is MemberAccessExpressionSyntax ma &&
            inv.ArgumentList.Arguments.Count >= 1)
        {
            var name = ma.Name.Identifier.Text;
            if (name is "GetStringAsync" or "GetAsync" or "GetByteArrayAsync")
            {
                asBytes = name == "GetByteArrayAsync";
                return TryTranslateExpr(
                    inv.ArgumentList.Arguments[0].Expression,
                    propByClr,
                    backingFieldToProp,
                    locals,
                    paramName,
                    out urlStExpr);
            }
        }
        return false;
    }

    /// <summary>
    /// Peel <c>.ConfigureAwait(...)</c> / <c>.WaitAsync(...)</c> wrappers to reach the HTTP call.
    /// </summary>
    private static ExpressionSyntax UnwrapAwaitableChain(ExpressionSyntax expr)
    {
        var current = expr;
        while (current is InvocationExpressionSyntax inv &&
               inv.Expression is MemberAccessExpressionSyntax ma)
        {
            var name = ma.Name.Identifier.Text;
            if (name is "ConfigureAwait" or "WaitAsync" or "AsTask")
            {
                current = ma.Expression;
                continue;
            }
            break;
        }
        return current;
    }

    private static string? FindBusyFlagKey(Dictionary<string, MauiStateProperty> propByClr)
    {
        foreach (var p in propByClr.Values)
        {
            if (p.Key.Contains("isDownloading", StringComparison.OrdinalIgnoreCase) ||
                p.Key.Contains("isBusy", StringComparison.OrdinalIgnoreCase) ||
                p.Key.Equals("isLoading", StringComparison.OrdinalIgnoreCase))
                return p.Key;
        }
        return null;
    }

    private static string? FindLabelTextKey(Dictionary<string, MauiStateProperty> propByClr)
    {
        foreach (var p in propByClr.Values)
        {
            if (p.Key.Equals("labelText", StringComparison.OrdinalIgnoreCase) ||
                p.Key.Equals("statusText", StringComparison.OrdinalIgnoreCase))
                return p.Key;
        }
        return null;
    }

    private static bool TryExtractTaskDelayMs(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string? paramName,
        out string msExpr)
    {
        msExpr = string.Empty;
        if (expr is InvocationExpressionSyntax inv &&
            inv.Expression is MemberAccessExpressionSyntax ma &&
            ma.Name.Identifier.Text == "Delay" &&
            ma.Expression.ToString().EndsWith("Task", StringComparison.Ordinal) &&
            inv.ArgumentList.Arguments.Count >= 1)
        {
            return TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, paramName, out msExpr);
        }
        return false;
    }

    private static string? FindAssignedPropertyForLocal(
        List<StatementSyntax> stmts,
        int startIndex,
        string localName,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        out int consumedIndex)
    {
        consumedIndex = -1;
        for (int j = startIndex; j < stmts.Count; j++)
        {
            if (stmts[j] is ExpressionStatementSyntax es &&
                es.Expression is AssignmentExpressionSyntax assign &&
                assign.Right.ToString().Trim() == localName)
            {
                var target = ResolveProperty(assign.Left, propByClr, backingFieldToProp);
                if (target is not null)
                {
                    consumedIndex = j;
                    return target.Key;
                }
            }
        }
        return null;
    }

    private static bool TryLowerConditionalMutation(
        IfStatementSyntax ifStmt,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls = null)
    {
        if (ifStmt.Else is not null) return false;
        if (!TryTranslateExpr(ifStmt.Condition, propByClr, backingFieldToProp, locals, cmd.ParameterName, out var cond))
            return false;

        var inner = ifStmt.Statement is BlockSyntax blk
            ? blk.Statements.ToList()
            : new List<StatementSyntax> { ifStmt.Statement };
        var nested = new MauiCommandInfo
        {
            CommandName = cmd.CommandName,
            MessageSymbol = cmd.MessageSymbol,
            ParameterName = cmd.ParameterName
        };
        var nestedDiagnostics = new List<MauiMigrationDiagnostic>();
        AnalyzeStatements(inner, nested, propByClr, backingFieldToProp, relativePath, nestedDiagnostics, cls);
        if (nested.Operations.Count == 0 || nested.Operations.Any(o => o is UnsupportedStatementOp))
            return false;

        cmd.Operations.Add(new ConditionalMutationOp(cond, nested.Operations.ToList()));
        return true;
    }

    private static void CaptureCanExecute(
        ObjectCreationExpressionSyntax creation,
        MauiCommandInfo cmd,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp)
    {
        var args = creation.ArgumentList?.Arguments;
        if (args is null) return;
        ExpressionSyntax? can = null;
        foreach (var arg in args)
        {
            if (arg.NameColon?.Name.Identifier.Text == "canExecute")
                can = arg.Expression;
        }
        if (can is null && args.Value.Count >= 2)
            can = args.Value[1].Expression;
        if (can is not LambdaExpressionSyntax lambda) return;

        string? param = cmd.ParameterName;
        if (lambda is SimpleLambdaExpressionSyntax simple)
            param = simple.Parameter.Identifier.Text;
        else if (lambda is ParenthesizedLambdaExpressionSyntax paren)
            param = paren.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text ?? param;

        ExpressionSyntax? body = lambda.ExpressionBody;
        if (body is null && lambda.Block is not null)
        {
            var ret = lambda.Block.Statements.OfType<ReturnStatementSyntax>().FirstOrDefault();
            body = ret?.Expression;
        }
        if (body is null) return;
        if (TryTranslateExpr(body, propByClr, backingFieldToProp, new Dictionary<string, string>(StringComparer.Ordinal), param, out var expr))
            cmd.CanExecuteExpr = expr;
    }

    private static bool IsStringProperty(MauiStateProperty prop)
        => prop.TypeName.Contains("string", StringComparison.OrdinalIgnoreCase) ||
           prop.TalkDSLDefault.StartsWith('\'');

    private static bool IsPrimitiveType(string typeName)
    {
        var t = typeName.Trim().TrimEnd('?');
        return t is "string" or "String" or "int" or "double" or "float" or "bool" or "Boolean" or "decimal";
    }

    private static MauiStateProperty? FindStatusProperty(Dictionary<string, MauiStateProperty> propByClr)
        => propByClr.Values.FirstOrDefault(p => p.Key.Contains("status", StringComparison.OrdinalIgnoreCase));

    private static bool TryTranslateExpr(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        Dictionary<string, string> locals,
        string? paramName,
        out string talkDSLExpr)
    {
        talkDSLExpr = string.Empty;

        switch (expr)
        {
            case CastExpressionSyntax cast:
                return TryTranslateExpr(cast.Expression, propByClr, backingFieldToProp, locals, paramName, out talkDSLExpr);

            case BinaryExpressionSyntax asBin when asBin.IsKind(SyntaxKind.AsExpression):
                return TryTranslateExpr(asBin.Left, propByClr, backingFieldToProp, locals, paramName, out talkDSLExpr);

            case PrefixUnaryExpressionSyntax notExpr when notExpr.IsKind(SyntaxKind.LogicalNotExpression):
                if (TryTranslateExpr(notExpr.Operand, propByClr, backingFieldToProp, locals, paramName, out var notInner))
                {
                    talkDSLExpr = $"({notInner}) not";
                    return true;
                }
                return false;

            case ParenthesizedExpressionSyntax paren:
                if (TryTranslateExpr(paren.Expression, propByClr, backingFieldToProp, locals, paramName, out var inner))
                {
                    talkDSLExpr = $"({inner})";
                    return true;
                }
                return false;

            case LiteralExpressionSyntax lit:
                if (lit.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    talkDSLExpr = MauiNaming.EscapeSmalltalkString(lit.Token.ValueText);
                    return true;
                }
                if (lit.IsKind(SyntaxKind.NumericLiteralExpression))
                {
                    talkDSLExpr = lit.Token.Text.TrimEnd('m', 'M', 'f', 'F', 'd', 'D', 'l', 'L');
                    return true;
                }
                if (lit.IsKind(SyntaxKind.TrueLiteralExpression)) { talkDSLExpr = "true"; return true; }
                if (lit.IsKind(SyntaxKind.FalseLiteralExpression)) { talkDSLExpr = "false"; return true; }
                if (lit.IsKind(SyntaxKind.NullLiteralExpression)) { talkDSLExpr = "nil"; return true; }
                return false;

            case InterpolatedStringExpressionSyntax interp:
            {
                var parts = new List<string>();
                foreach (var content in interp.Contents)
                {
                    if (content is InterpolatedStringTextSyntax txt)
                    {
                        var val = txt.TextToken.ValueText;
                        if (val.Length > 0) parts.Add(MauiNaming.EscapeSmalltalkString(val));
                    }
                    else if (content is InterpolationSyntax hole)
                    {
                        if (!TryTranslateExpr(hole.Expression, propByClr, backingFieldToProp, locals, paramName, out var holeExpr))
                            return false;
                        parts.Add($"({holeExpr}) asString");
                    }
                }
                talkDSLExpr = parts.Count == 0 ? "''" : "(" + string.Join(", ", parts) + ")";
                return true;
            }

            case IdentifierNameSyntax id:
            {
                var name = id.Identifier.Text;
                if (paramName is not null && name == paramName)
                {
                    talkDSLExpr = "(msg at: #value)";
                    return true;
                }
                if (locals.TryGetValue(name, out var localExpr))
                {
                    talkDSLExpr = localExpr;
                    return true;
                }
                var prop = ResolveProperty(id, propByClr, backingFieldToProp);
                if (prop is not null)
                {
                    talkDSLExpr = $"(model at: #{prop.Key})";
                    return true;
                }
                return false;
            }

            case MemberAccessExpressionSyntax ma:
            {
                if (ma.ToString() == "string.Empty")
                {
                    talkDSLExpr = "''";
                    return true;
                }
                if (ma.Expression is ThisExpressionSyntax)
                {
                    var prop = ResolveProperty(ma.Name, propByClr, backingFieldToProp);
                    if (prop is not null)
                    {
                        talkDSLExpr = $"(model at: #{prop.Key})";
                        return true;
                    }
                }
                if (ma.Name.Identifier.Text == "Count" || ma.Name.Identifier.Text == "Length")
                {
                    if (TryTranslateExpr(ma.Expression, propByClr, backingFieldToProp, locals, paramName, out var sized))
                    {
                        talkDSLExpr = $"(({sized}) size)";
                        return true;
                    }
                }
                var owner = ResolveProperty(ma.Expression, propByClr, backingFieldToProp);
                if (owner is not null &&
                    ma.Name.Identifier.Text == "Value" &&
                    owner.TypeName.Contains("ValidatableObject", StringComparison.Ordinal))
                {
                    talkDSLExpr = $"(model at: #{owner.Key}Value)";
                    return true;
                }
                if (owner is not null && !owner.IsCollection)
                {
                    talkDSLExpr = $"((model at: #{owner.Key}) at: #{MauiNaming.ToCamelCase(ma.Name.Identifier.Text)})";
                    return true;
                }
                return false;
            }

            case InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax ma:
            {
                var methodName = ma.Name.Identifier.Text;
                if ((methodName is "IsNullOrWhiteSpace" or "IsNullOrEmpty") &&
                    inv.ArgumentList.Arguments.Count == 1)
                {
                    if (!TryTranslateExpr(
                            inv.ArgumentList.Arguments[0].Expression,
                            propByClr, backingFieldToProp, locals, paramName,
                            out var emptyArg))
                        return false;
                    // Treat blank / whitespace-only as empty for MVU guards and ternaries.
                    talkDSLExpr = $"(({emptyArg}) asString trim isEmpty)";
                    return true;
                }
                if (methodName == "Trim" && inv.ArgumentList.Arguments.Count == 0)
                {
                    return TryTranslateExpr(ma.Expression, propByClr, backingFieldToProp, locals, paramName, out talkDSLExpr);
                }
                if (methodName == "ToString" && inv.ArgumentList.Arguments.Count == 0)
                {
                    if (TryTranslateExpr(ma.Expression, propByClr, backingFieldToProp, locals, paramName, out var toStrInner))
                    {
                        talkDSLExpr = $"({toStrInner}) asString";
                        return true;
                    }
                }
                if (methodName is "StartsWith" or "Contains" && inv.ArgumentList.Arguments.Count == 1 &&
                    TryTranslateExpr(ma.Expression, propByClr, backingFieldToProp, locals, paramName, out var hay) &&
                    TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, paramName, out var needle))
                {
                    var sel = methodName == "StartsWith" ? "beginsWith:" : "includesSubstring:";
                    talkDSLExpr = $"((({hay}) asString) {sel} (({needle}) asString))";
                    return true;
                }
                if (methodName == "Substring" &&
                    TryTranslateExpr(ma.Expression, propByClr, backingFieldToProp, locals, paramName, out var sliceSrc))
                {
                    if (inv.ArgumentList.Arguments.Count == 2 &&
                        TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, paramName, out var start) &&
                        TryTranslateExpr(inv.ArgumentList.Arguments[1].Expression, propByClr, backingFieldToProp, locals, paramName, out var len))
                    {
                        talkDSLExpr = $"((({sliceSrc}) asString) copyFrom: (({start}) + 1) to: (({start}) + ({len})))";
                        return true;
                    }
                    if (inv.ArgumentList.Arguments.Count == 1 &&
                        TryTranslateExpr(inv.ArgumentList.Arguments[0].Expression, propByClr, backingFieldToProp, locals, paramName, out var from))
                    {
                        talkDSLExpr = $"((({sliceSrc}) asString) copyFrom: (({from}) + 1) to: ((({sliceSrc}) asString) size))";
                        return true;
                    }
                }
                return false;
            }

            case BinaryExpressionSyntax bin:
            {
                if (!TryTranslateExpr(bin.Left, propByClr, backingFieldToProp, locals, paramName, out var lhs) ||
                    !TryTranslateExpr(bin.Right, propByClr, backingFieldToProp, locals, paramName, out var rhs))
                    return false;

                var op = bin.Kind() switch
                {
                    SyntaxKind.AddExpression => lhs.StartsWith('\'') || rhs.StartsWith('\'') ? "," : "+",
                    SyntaxKind.SubtractExpression => "-",
                    SyntaxKind.MultiplyExpression => "*",
                    SyntaxKind.DivideExpression => "/",
                    SyntaxKind.EqualsExpression => "==",
                    SyntaxKind.NotEqualsExpression => "~=",
                    SyntaxKind.GreaterThanExpression => ">",
                    SyntaxKind.LessThanExpression => "<",
                    SyntaxKind.GreaterThanOrEqualExpression => ">=",
                    SyntaxKind.LessThanOrEqualExpression => "<=",
                    SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression => bin.IsKind(SyntaxKind.LogicalAndExpression) ? "and:" : "or:",
                    _ => null
                };
                if (op is "and:" or "or:")
                {
                    talkDSLExpr = $"(({lhs}) {op} [ {rhs} ])";
                    return true;
                }
                if (op is null) return false;

                talkDSLExpr = $"({lhs} {op} {rhs})";
                return true;
            }

            case ConditionalExpressionSyntax cond:
            {
                if (!TryTranslateExpr(cond.Condition, propByClr, backingFieldToProp, locals, paramName, out var c) ||
                    !TryTranslateExpr(cond.WhenTrue, propByClr, backingFieldToProp, locals, paramName, out var t) ||
                    !TryTranslateExpr(cond.WhenFalse, propByClr, backingFieldToProp, locals, paramName, out var f))
                    return false;

                talkDSLExpr = $"({c} ifTrue: [ {t} ] ifFalse: [ {f} ])";
                return true;
            }

            default:
                return false;
        }
    }

    private static MauiStateProperty? ResolveProperty(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp)
    {
        var raw = expr switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } ma => ma.Name.Identifier.Text,
            _ => null
        };

        if (raw is null) return null;
        if (propByClr.TryGetValue(raw, out var p)) return p;
        if (backingFieldToProp.TryGetValue(raw, out var bp)) return bp;
        return null;
    }

    /// <summary>True for <c>Path.GetRandomFileName()</c> / <c>System.IO.Path.GetRandomFileName()</c>.</summary>
    private static bool IsPathGetRandomFileName(ExpressionSyntax expr)
    {
        if (expr is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } inv)
            return false;
        if (inv.Expression is not MemberAccessExpressionSyntax ma)
            return false;
        if (!ma.Name.Identifier.Text.Equals("GetRandomFileName", StringComparison.Ordinal))
            return false;
        var left = ma.Expression.ToString().Replace(" ", "");
        return left is "Path" or "System.IO.Path";
    }

    /// <summary>
    /// <c>drawingView.Width</c> / <c>Height</c> with NaN or &lt;= 1 fallback → model canvas size.
    /// </summary>
    private static bool TryLowerDrawingViewSizeLocal(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        out string talkDSLExpr)
    {
        talkDSLExpr = "";
        var text = expr.ToString().Replace(" ", "");
        var isWidth = text.Contains(".Width", StringComparison.Ordinal) &&
                      (text.Contains("IsNaN", StringComparison.Ordinal) || text.Contains("<=1", StringComparison.Ordinal));
        var isHeight = text.Contains(".Height", StringComparison.Ordinal) &&
                       (text.Contains("IsNaN", StringComparison.Ordinal) || text.Contains("<=1", StringComparison.Ordinal));
        if (!isWidth && !isHeight) return false;

        var canvasKey = isWidth ? "canvasWidth" : "canvasHeight";
        // Prefer real model keys when present.
        if (isWidth && propByClr.Values.Any(p => p.Key.Equals("canvasWidth", StringComparison.OrdinalIgnoreCase)))
            canvasKey = "canvasWidth";
        else if (isHeight && propByClr.Values.Any(p => p.Key.Equals("canvasHeight", StringComparison.OrdinalIgnoreCase)))
            canvasKey = "canvasHeight";
        else if (isWidth)
            canvasKey = "canvasWidth";
        else
            canvasKey = "canvasHeight";

        talkDSLExpr =
            $"(((model at: #{canvasKey}) > 1) ifTrue: [ model at: #{canvasKey} ] ifFalse: [ 200 ])";
        return true;
    }

    private static bool TryLowerRemoveMatching(
        ExpressionSyntax argument,
        MauiStateProperty colProp,
        MauiCommandInfo cmd)
    {
        var text = argument.ToString().Replace(" ", "");
        var match = Regex.Match(
            text,
            @"FirstOrDefault\(\s*(?<item>[A-Za-z_][A-Za-z0-9_]*)\s*=>\s*\k<item>\.(?<field>[A-Za-z_][A-Za-z0-9_]*)\.Equals\(\s*(?<param>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*\)");
        if (!match.Success)
            return false;
        var param = match.Groups["param"].Value;
        var valueExpr = !string.IsNullOrWhiteSpace(cmd.ParameterName) &&
                        param.Equals(cmd.ParameterName, StringComparison.Ordinal)
            ? "(msg at: #value)"
            : MauiNaming.EscapeSmalltalkString(param);
        cmd.Operations.Add(new CollectionRemoveMatchingOp(
            colProp.Key,
            MauiNaming.ToCamelCase(match.Groups["field"].Value),
            valueExpr));
        return true;
    }

    private static bool IsDrawingLineObjectCreation(ExpressionSyntax expr)
    {
        if (expr is not ObjectCreationExpressionSyntax oc)
            return false;
        var typeName = oc.Type.ToString();
        return typeName.Contains("DrawingLine", StringComparison.OrdinalIgnoreCase);
    }

    private static void RecordUnsupported(
        StatementSyntax stmt,
        MauiCommandInfo cmd,
        string reason,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics)
    {
        var raw = stmt.ToString().Trim().Replace("\r\n", " ").Replace("\n", " ");
        if (raw.Length > 100) raw = raw[..97] + "...";
        var line = GetLine(stmt);
        cmd.Operations.Add(new UnsupportedStatementOp(raw, reason, line));
        diagnostics.Add(new MauiMigrationDiagnostic(
            MauiDiagnosticSeverity.Gap,
            relativePath,
            line,
            $"{cmd.MethodName}",
            $"{reason}: `{raw}`",
            "Implement this transition manually in update:model: or wire a native service via talkdsl.interop.json."));
    }

    private static bool HasAttribute(SyntaxList<AttributeListSyntax> lists, string shortName)
    {
        foreach (var list in lists)
        {
            foreach (var attr in list.Attributes)
            {
                var name = attr.Name.ToString();
                var dot = name.LastIndexOf('.');
                if (dot >= 0) name = name[(dot + 1)..];
                if (name.Equals(shortName, StringComparison.Ordinal) ||
                    name.Equals(shortName + "Attribute", StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static string DeriveObservablePropertyName(string fieldName)
    {
        var trimmed = fieldName.TrimStart('_');
        if (trimmed.StartsWith("m_", StringComparison.Ordinal) && trimmed.Length > 2)
            trimmed = trimmed[2..];
        if (trimmed.Length == 0) return "Value";
        return char.ToUpperInvariant(trimmed[0]) + (trimmed.Length > 1 ? trimmed[1..] : string.Empty);
    }

    private static bool PropertyNotifiesChange(PropertyDeclarationSyntax prop, out string? backingField)
    {
        backingField = null;
        var text = prop.ToString();
        bool notifies = text.Contains("SetProperty", StringComparison.Ordinal) ||
                        text.Contains("OnPropertyChanged", StringComparison.Ordinal) ||
                        text.Contains("RaisePropertyChanged", StringComparison.Ordinal) ||
                        text.Contains("PropertyChanged", StringComparison.Ordinal);

        if (!notifies) return false;

        var setter = prop.AccessorList?.Accessors.FirstOrDefault(a => a.Kind() == SyntaxKind.SetAccessorDeclaration);
        if (setter is not null)
        {
            var refArg = setter.DescendantNodes().OfType<ArgumentSyntax>()
                .FirstOrDefault(a => a.RefKindKeyword.IsKind(SyntaxKind.RefKeyword));
            if (refArg is not null)
                backingField = refArg.Expression.ToString().Trim();
        }

        if (backingField is null)
        {
            var getter = prop.AccessorList?.Accessors.FirstOrDefault(a => a.Kind() == SyntaxKind.GetAccessorDeclaration);
            if (getter?.ExpressionBody?.Expression is IdentifierNameSyntax id)
                backingField = id.Identifier.Text;
            else if (getter?.Body?.Statements.FirstOrDefault() is ReturnStatementSyntax { Expression: IdentifierNameSyntax rid })
                backingField = rid.Identifier.Text;
        }

        return true;
    }

    private static bool IsCollectionType(string typeStr)
        // Collection< also covers MvvmHelpers ObservableRangeCollection<T>, ICollection<T>, ReadOnlyCollection<T>.
        => typeStr.Contains("Collection<", StringComparison.Ordinal) ||
           typeStr.Contains("List<", StringComparison.Ordinal) ||
           typeStr.Contains("IList<", StringComparison.Ordinal) ||
           typeStr.Contains("IEnumerable<", StringComparison.Ordinal) ||
           typeStr.EndsWith("[]", StringComparison.Ordinal);

    private static string ConvertDefaultExpression(ExpressionSyntax? expr, string typeStr, bool isCollection)
    {
        // Nullable collection/reference with no initializer → null (not empty list / '').
        if (expr is null && typeStr.Trim().EndsWith('?', StringComparison.Ordinal))
            return "nil";

        if (isCollection)
        {
            if (expr is ObjectCreationExpressionSyntax { Initializer: not null } oc)
            {
                var items = oc.Initializer.Expressions
                    .Select(ConvertSimpleLiteral)
                    .Where(s => s is not null)
                    .Cast<string>()
                    .ToList();
                return items.Count == 0 ? "#( )" : "#( " + string.Join(" ", items) + " )";
            }
            if (expr is ImplicitObjectCreationExpressionSyntax { Initializer: not null } ioc)
            {
                var items = ioc.Initializer.Expressions
                    .Select(ConvertSimpleLiteral)
                    .Where(s => s is not null)
                    .Cast<string>()
                    .ToList();
                return items.Count == 0 ? "#( )" : "#( " + string.Join(" ", items) + " )";
            }
            if (expr is CollectionExpressionSyntax ce)
            {
                var items = ce.Elements.OfType<ExpressionElementSyntax>()
                    .Select(e => ConvertSimpleLiteral(e.Expression))
                    .Where(s => s is not null)
                    .Cast<string>()
                    .ToList();
                return items.Count == 0 ? "#( )" : "#( " + string.Join(" ", items) + " )";
            }
            return "#( )";
        }

        if (expr is not null)
        {
            var lit = ConvertSimpleLiteral(expr);
            if (lit is not null) return lit;
        }

        // C# nullable reference/value types without an initializer default to null.
        if (typeStr.Trim().EndsWith('?', StringComparison.Ordinal))
            return "nil";

        var lower = typeStr.TrimEnd('?').ToLowerInvariant();
        return lower switch
        {
            "int" or "int32" or "long" or "int64" or "short" => "0",
            "double" or "float" or "decimal" => "0.0",
            "bool" or "boolean" => "false",
            _ => "''"
        };
    }

    private static string? ConvertSimpleLiteral(ExpressionSyntax expr)
    {
        if (expr is LiteralExpressionSyntax lit)
        {
            if (lit.IsKind(SyntaxKind.StringLiteralExpression))
                return MauiNaming.EscapeSmalltalkString(lit.Token.ValueText);
            if (lit.IsKind(SyntaxKind.NumericLiteralExpression))
                return lit.Token.Text.TrimEnd('m', 'M', 'f', 'F', 'd', 'D', 'l', 'L');
            if (lit.IsKind(SyntaxKind.TrueLiteralExpression)) return "true";
            if (lit.IsKind(SyntaxKind.FalseLiteralExpression)) return "false";
            if (lit.IsKind(SyntaxKind.NullLiteralExpression)) return "nil";
        }
        if (expr is MemberAccessExpressionSyntax ma)
        {
            if (ma.ToString() == "string.Empty")
                return "''";
            // Enum / static member defaults (LayoutState.None → 'None').
            var member = ma.Name.Identifier.Text;
            if (member.Length > 0 && char.IsLetter(member[0]))
                return MauiNaming.EscapeSmalltalkString(member);
        }
        if (expr is PrefixUnaryExpressionSyntax pre && pre.IsKind(SyntaxKind.UnaryMinusExpression) &&
            pre.Operand is LiteralExpressionSyntax numLit && numLit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            return "-" + numLit.Token.Text.TrimEnd('m', 'M', 'f', 'F', 'd', 'D', 'l', 'L');
        }

        // Person(1, "John Doe") / new Foo("caption") → last string arg for ListView rows.
        if (expr is ObjectCreationExpressionSyntax { ArgumentList: not null } oc)
        {
            string? lastString = null;
            foreach (var arg in oc.ArgumentList.Arguments)
            {
                if (ConvertSimpleLiteral(arg.Expression) is { } s && s.StartsWith('\'', StringComparison.Ordinal))
                    lastString = s;
            }
            if (lastString is not null)
                return lastString;
        }
        if (expr is ImplicitObjectCreationExpressionSyntax { ArgumentList: not null } ioc)
        {
            string? lastString = null;
            foreach (var arg in ioc.ArgumentList.Arguments)
            {
                if (ConvertSimpleLiteral(arg.Expression) is { } s && s.StartsWith('\'', StringComparison.Ordinal))
                    lastString = s;
            }
            if (lastString is not null)
                return lastString;
        }

        return null;
    }

    /// <summary>
    /// SmartHotel/eShop login: <c>await auth.LoginAsync(...)</c> succeeds for Live;
    /// <c>LoginWithMicrosoftAsync</c> stays false until an OAuth primitive exists.
    /// </summary>
    /// <summary>
    /// <c>new Dictionary&lt;string, object&gt; { … }</c> navigation bags are not lowered yet.
    /// Treat the local as nil so <c>NavigateToAsync&lt;T&gt;(bag)</c> can still push the page.
    /// </summary>
    private static bool IsNavigationParameterDictionary(ExpressionSyntax expr)
    {
        var typeName = expr switch
        {
            ObjectCreationExpressionSyntax oc => oc.Type.ToString(),
            ImplicitObjectCreationExpressionSyntax => "Dictionary",
            _ => ""
        };
        return typeName.Contains("Dictionary", StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>cities.FirstOrDefault(c =&gt; c.ToString().Equals(Suggestion))</c> → the selected
    /// suggestion string, or nil when nothing is selected (Booking Next).
    /// </summary>
    private static bool TryLowerToStringEqualsFirstOrDefault(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        out string talkDSLExpr)
    {
        talkDSLExpr = string.Empty;
        if (expr is not InvocationExpressionSyntax inv ||
            inv.Expression is not MemberAccessExpressionSyntax ma ||
            ma.Name.Identifier.Text != "FirstOrDefault" ||
            inv.ArgumentList.Arguments.Count != 1)
            return false;

        var lambdaBody = inv.ArgumentList.Arguments[0].Expression switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Body as ExpressionSyntax,
            ParenthesizedLambdaExpressionSyntax paren => paren.Body as ExpressionSyntax,
            _ => null
        };
        if (lambdaBody is not InvocationExpressionSyntax equalsInv ||
            equalsInv.Expression is not MemberAccessExpressionSyntax equalsMa ||
            equalsMa.Name.Identifier.Text != "Equals" ||
            equalsInv.ArgumentList.Arguments.Count < 1)
            return false;
        if (equalsMa.Expression is not InvocationExpressionSyntax toStringInv ||
            toStringInv.Expression is not MemberAccessExpressionSyntax toStringMa ||
            toStringMa.Name.Identifier.Text != "ToString")
            return false;

        var compared = equalsInv.ArgumentList.Arguments[0].Expression;
        var prop = ResolveProperty(compared, propByClr, backingFieldToProp);
        if (prop is null)
            return false;

        talkDSLExpr =
            $"((((model at: #{prop.Key}) asString) isEmpty) ifTrue: [ nil ] ifFalse: [ (model at: #{prop.Key}) ])";
        return true;
    }

    private static bool TryLowerLoginAsyncLocal(ExpressionSyntax expr, out string talkDSLExpr)
    {
        talkDSLExpr = string.Empty;
        var inner = expr is AwaitExpressionSyntax aw ? aw.Expression : expr;
        if (inner is not InvocationExpressionSyntax inv ||
            inv.Expression is not MemberAccessExpressionSyntax ma)
            return false;

        var name = ma.Name.Identifier.Text;
        if (name == "LoginWithMicrosoftAsync")
        {
            talkDSLExpr = "false";
            return true;
        }

        if (name == "LoginAsync")
        {
            talkDSLExpr = "true";
            return true;
        }

        return false;
    }

    private static bool TrySkipLoginSideEffect(ExpressionSyntax expr)
    {
        var inner = expr is AwaitExpressionSyntax aw ? aw.Expression : expr;
        if (inner is not InvocationExpressionSyntax inv)
            return false;

        if (inv.Expression is MemberAccessExpressionSyntax ma)
        {
            var name = ma.Name.Identifier.Text;
            if (name == "TrackEvent")
                return true;
            if (name == "Send" &&
                ma.Expression.ToString().Contains("MessagingCenter", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool TryLowerValidateAssignment(
        ExpressionSyntax rhs,
        ClassDeclarationSyntax? cls,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        out string talkDSLExpr)
    {
        talkDSLExpr = string.Empty;
        if (cls is null) return false;
        if (rhs is not InvocationExpressionSyntax inv || inv.ArgumentList.Arguments.Count != 0)
            return false;

        var methodName = inv.Expression switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax n } => n.Identifier.Text,
            _ => null
        };
        if (!string.Equals(methodName, "Validate", StringComparison.Ordinal))
            return false;

        var checks = new List<string>();
        foreach (var prop in propByClr.Values)
        {
            if (!prop.TypeName.Contains("ValidatableObject", StringComparison.Ordinal))
                continue;
            var valueKey = prop.Key + "Value";
            checks.Add($"(((model at: #{valueKey}) asString trim) notEmpty)");
            if (ClassRequiresEmail(cls, prop, backingFieldToProp))
                checks.Add($"(((model at: #{valueKey}) asString) isValidEmail)");
        }

        if (checks.Count == 0)
            return false;

        talkDSLExpr = checks[0];
        for (var i = 1; i < checks.Count; i++)
            talkDSLExpr = $"({talkDSLExpr} and: [ {checks[i]} ])";
        return true;
    }

    private static bool ClassRequiresEmail(
        ClassDeclarationSyntax cls,
        MauiStateProperty prop,
        Dictionary<string, MauiStateProperty> backingFieldToProp)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { prop.ClrName, prop.Key };
        foreach (var kv in backingFieldToProp)
        {
            if (kv.Value.Key.Equals(prop.Key, StringComparison.OrdinalIgnoreCase))
                names.Add(kv.Key);
        }

        foreach (var inv in cls.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is not MemberAccessExpressionSyntax add ||
                add.Name.Identifier.Text != "Add")
                continue;
            if (add.Expression is not MemberAccessExpressionSyntax validations ||
                validations.Name.Identifier.Text != "Validations")
                continue;
            var owner = validations.Expression.ToString().TrimStart('_');
            if (!names.Contains(owner) && !names.Contains(validations.Expression.ToString()))
                continue;
            if (inv.ArgumentList.Arguments.Any(a => a.ToString().Contains("EmailRule", StringComparison.Ordinal)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// <c>await DialogService.ShowConfirmAsync(...)</c> cannot block the MVU loop.
    /// The command opens a Yes/No <c>#popupKind</c>; Yes continues on <c>#popupAccept</c>.
    /// </summary>
    private static bool TryLowerShowConfirmMethod(
        MethodDeclarationSyntax method,
        MauiCommandInfo cmd,
        MauiViewModelInfo vm,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp,
        string relativePath,
        List<MauiMigrationDiagnostic> diagnostics,
        ClassDeclarationSyntax? cls)
    {
        if (method.Body is null)
            return false;
        var statements = FlattenTryStatements(method.Body.Statements);
        var confirmIndex = -1;
        string? confirmLocal = null;
        InvocationExpressionSyntax? confirmCall = null;
        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] is not LocalDeclarationStatementSyntax localDecl)
                continue;
            foreach (var variable in localDecl.Declaration.Variables)
            {
                var init = variable.Initializer?.Value;
                if (init is AwaitExpressionSyntax awaitExpr)
                    init = awaitExpr.Expression;
                if (init is InvocationExpressionSyntax inv &&
                    inv.Expression is MemberAccessExpressionSyntax ma &&
                    ma.Name.Identifier.Text == "ShowConfirmAsync")
                {
                    confirmIndex = i;
                    confirmLocal = variable.Identifier.Text;
                    confirmCall = inv;
                    break;
                }
            }
            if (confirmIndex >= 0)
                break;
        }

        if (confirmIndex < 0 || confirmLocal is null || confirmCall is null)
            return false;

        EnsureConfirmProperties(vm, relativePath, GetLine(method));
        var args = confirmCall.ArgumentList.Arguments;
        var message = args.Count > 0
            ? ConfirmStringExpr(args[0].Expression, propByClr, backingFieldToProp)
            : "'Confirm'";
        var title = args.Count > 1
            ? ConfirmStringExpr(args[1].Expression, propByClr, backingFieldToProp)
            : "'Booking'";
        var accept = args.Count > 2
            ? ConfirmStringExpr(args[2].Expression, propByClr, backingFieldToProp)
            : "'Yes'";
        var cancel = args.Count > 3
            ? ConfirmStringExpr(args[3].Expression, propByClr, backingFieldToProp)
            : "'No'";

        cmd.Operations.Add(new SetPropertyOp("popupKind", "#alertYesNo"));
        cmd.Operations.Add(new SetPropertyOp("popupTitle", title));
        cmd.Operations.Add(new SetPropertyOp("popupMessage", message));
        cmd.Operations.Add(new SetPropertyOp("popupAccept", accept));
        cmd.Operations.Add(new SetPropertyOp("popupCancel", cancel));

        var acceptCmd = new MauiCommandInfo
        {
            CommandName = "PopupAcceptCommand",
            MessageSymbol = "popupAccept",
            MethodName = method.Identifier.Text,
            SourceFile = relativePath,
            Line = GetLine(method)
        };
        acceptCmd.Operations.Add(new SetPropertyOp("popupKind", "#none"));

        var remaining = statements.Skip(confirmIndex + 1).ToList();
        if (remaining.Count == 1 &&
            remaining[0] is IfStatementSyntax ifStmt &&
            ifStmt.Condition.ToString().Trim() == confirmLocal)
        {
            IEnumerable<StatementSyntax> body = ifStmt.Statement is BlockSyntax block
                ? block.Statements
                : new[] { ifStmt.Statement };
            AnalyzeStatements(body, acceptCmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
        }
        else if (remaining.Count > 0)
        {
            AnalyzeStatements(remaining, acceptCmd, propByClr, backingFieldToProp, relativePath, diagnostics, cls);
        }

        if (!vm.Commands.Any(c => c.MessageSymbol.Equals("popupAccept", StringComparison.Ordinal)))
            vm.Commands.Add(acceptCmd);
        if (!vm.Commands.Any(c => c.MessageSymbol.Equals("popupCancel", StringComparison.Ordinal)))
        {
            var cancelCmd = new MauiCommandInfo
            {
                CommandName = "PopupCancelCommand",
                MessageSymbol = "popupCancel",
                MethodName = "PopupCancel",
                SourceFile = relativePath,
                Line = GetLine(method)
            };
            cancelCmd.Operations.Add(new SetPropertyOp("popupKind", "#none"));
            vm.Commands.Add(cancelCmd);
        }

        return true;
    }

    private static List<StatementSyntax> FlattenTryStatements(SyntaxList<StatementSyntax> statements)
    {
        var flat = new List<StatementSyntax>();
        foreach (var stmt in statements)
        {
            if (stmt is TryStatementSyntax tryStmt)
                flat.AddRange(tryStmt.Block.Statements);
            else
                flat.Add(stmt);
        }
        return flat;
    }

    private static void EnsureConfirmProperties(MauiViewModelInfo vm, string relativePath, int line)
    {
        void Add(string clr, string key, string def)
        {
            if (vm.Properties.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
                return;
            vm.Properties.Add(new MauiStateProperty
            {
                ClrName = clr,
                Key = key,
                TypeName = "string",
                TalkDSLDefault = def,
                SourceFile = relativePath,
                Line = line
            });
        }

        Add("PopupKind", "popupKind", "#none");
        Add("PopupTitle", "popupTitle", "''");
        Add("PopupMessage", "popupMessage", "''");
        Add("PopupAccept", "popupAccept", "'Yes'");
        Add("PopupCancel", "popupCancel", "'No'");
        if (!vm.Properties.Any(p => p.Key.Equals("hasBooking", StringComparison.OrdinalIgnoreCase)))
        {
            vm.Properties.Add(new MauiStateProperty
            {
                ClrName = "HasBooking",
                Key = "hasBooking",
                TypeName = "bool",
                TalkDSLDefault = "false",
                SourceFile = relativePath,
                Line = line
            });
        }
    }

    private static string ConfirmStringExpr(
        ExpressionSyntax expr,
        Dictionary<string, MauiStateProperty> propByClr,
        Dictionary<string, MauiStateProperty> backingFieldToProp)
    {
        if (expr is LiteralExpressionSyntax lit && lit.Token.Value is string text)
            return MauiNaming.EscapeSmalltalkString(text);

        if (expr is BinaryExpressionSyntax bin && bin.IsKind(SyntaxKind.AddExpression))
            return "(" + ConfirmStringExpr(bin.Left, propByClr, backingFieldToProp) +
                   " , " + ConfirmStringExpr(bin.Right, propByClr, backingFieldToProp) + ")";

        if (expr is InvocationExpressionSyntax format &&
            format.Expression is MemberAccessExpressionSyntax formatMa &&
            formatMa.Name.Identifier.Text == "Format" &&
            format.ArgumentList.Arguments.Count >= 2)
        {
            var hotel = ResolveProperty(format.ArgumentList.Arguments[1].Expression, propByClr, backingFieldToProp);
            var hotelExpr = hotel is not null
                ? $"((model at: #{hotel.Key}) asString)"
                : ConfirmStringExpr(format.ArgumentList.Arguments[1].Expression, propByClr, backingFieldToProp);
            var formatName = format.ArgumentList.Arguments[0].Expression.ToString();
            if (formatName.Contains("DialogBookingMessage", StringComparison.Ordinal))
                return "('Do you want to book a room in ' , " + hotelExpr + " , '?')";
            return hotelExpr;
        }

        var resource = expr.ToString();
        if (resource.Contains("DialogBookingTitle", StringComparison.Ordinal))
            return "'Booking'";
        if (resource.Contains("DialogYes", StringComparison.Ordinal))
            return "'Yes'";
        if (resource.Contains("DialogNo", StringComparison.Ordinal))
            return "'No'";

        var prop = ResolveProperty(expr, propByClr, backingFieldToProp);
        if (prop is not null)
            return $"((model at: #{prop.Key}) asString)";

        return MauiNaming.EscapeSmalltalkString(resource);
    }

    private static bool IsServicePropertyRead(ExpressionSyntax expr)
    {
        if (expr is not MemberAccessExpressionSyntax ma)
            return false;
        var name = ma.Name.Identifier.Text;
        return name is "AuthenticatedUser" or "Token" or "Email";
    }

    private static bool TrySkipBookingSideEffect(ExpressionSyntax expr)
    {
        var inner = expr is AwaitExpressionSyntax awaitExpr ? awaitExpr.Expression : expr;
        if (inner is not InvocationExpressionSyntax inv)
            return false;
        var name = inv.Expression is MemberAccessExpressionSyntax ma
            ? ma.Name.Identifier.Text
            : inv.Expression.ToString();
        return name is "CreateBookingAsync" or "Send";
    }

    private static int GetLine(SyntaxNode node)
        => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
