using St2Native.Core.AppIr;
using St2Native.Core.Migration.Maui;

namespace St2Native.Core.AppIrBridge;

public sealed record MauiToAppIrResult(MauiMigrationResult Migration, AppIrDocument Document, AppIrLiftReport Report, string DocumentPath);

/// <summary>
/// MAUI → AppIr: migrates to TalkDSL (the existing MAUI → TalkDSL pipeline), lifts the result, then
/// adds the MVVM structure the MVU form loses (view-model grouping, command names, CanExecute guards).
/// </summary>
public static class MauiToAppIr
{
    public const string SchemaFileName = "appir.schema.json";

    public static MauiToAppIrResult Migrate(string mauiProjectDir, string outputDir, bool buildNativeTargets = false)
    {
        var migration = MauiMigrator.Migrate(mauiProjectDir, outputDir, buildNativeTargets);
        var project = MauiProjectScanner.Scan(mauiProjectDir);
        var doc = TalkDslToAppIr.LiftProject(migration.OutputDirectory, out var report);
        ApplyMvvmOverlay(doc, project);
        doc.Origin = new AppIrOrigin { Kind = "maui", Path = Path.GetFullPath(mauiProjectDir) };

        var path = DefaultDocumentPath(migration.OutputDirectory, doc);
        Save(doc, path);
        return new MauiToAppIrResult(migration, doc, report, path);
    }

    /// <summary>Records view models, their properties and commands, and command guards on actions.</summary>
    public static void ApplyMvvmOverlay(AppIrDocument doc, MauiProjectInfo project)
    {
        doc.Pattern = "mvvm";
        if (doc.App is null) return;

        var pageByViewModel = project.Pages
            .Where(p => p.ViewModel is not null)
            .GroupBy(p => p.ViewModel!.ClassName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().PageName, StringComparer.Ordinal);
        var actions = doc.App.Update?.Actions.ToDictionary(a => a.Name, StringComparer.Ordinal)
                      ?? new Dictionary<string, AppIrAction>(StringComparer.Ordinal);
        var viewModels = project.ViewModels
            .Concat(project.Pages.Select(p => p.ViewModel).OfType<MauiViewModelInfo>())
            .DistinctBy(vm => vm.ClassName)
            .ToList();

        doc.App.ViewModels.Clear();
        foreach (var vm in viewModels)
        {
            var entry = new AppIrViewModel
            {
                Name = vm.ClassName,
                Page = pageByViewModel.GetValueOrDefault(vm.ClassName),
                Properties = vm.Properties.Select(p => p.Key).Distinct(StringComparer.Ordinal).ToList()
            };
            foreach (var command in vm.Commands)
            {
                entry.Commands.Add(new AppIrCommandBinding { Name = command.CommandName, Action = command.MessageSymbol, Parameter = command.ParameterName });
                if (command.CanExecuteExpr is { Length: > 0 } guard && actions.TryGetValue(command.MessageSymbol, out var action))
                    action.EnabledWhen = LiftGuard(guard, doc.App.Update!.ModelParameter);
            }
            doc.App.ViewModels.Add(entry);
        }

        foreach (var field in doc.App.State.Where(f => f.Type is null))
        {
            var property = viewModels.SelectMany(vm => vm.Properties).FirstOrDefault(p => p.Key == field.Name);
            if (property is not null && ClrToAppIrType(property) is { } type)
                field.Type = type;
        }
    }

    private static AppIrExpr LiftGuard(string talkDsl, string modelParameter)
        => StSyntax.TryParseExpression(talkDsl, out var node, out _) && node is not null
            ? AppIrTalkDslCodec.LiftExpr(node, new AppIrCodecScope(Model: modelParameter))
            : new AppIrRawExpr { Code = talkDsl };

    private static string? ClrToAppIrType(MauiStateProperty property)
    {
        var element = property.TypeName.Trim().TrimEnd('?') switch
        {
            "string" or "String" => "String",
            "int" or "long" or "short" or "Int32" or "Int64" => "Int64",
            "double" or "float" or "decimal" or "Double" or "Single" => "Float64",
            "bool" or "Boolean" => "Bool",
            _ => null
        };
        if (property.IsCollection)
        {
            var inner = property.TypeName.Contains('<') ? property.TypeName[(property.TypeName.IndexOf('<') + 1)..].TrimEnd('>') : null;
            var innerType = inner is null ? null : ClrToAppIrType(new MauiStateProperty { TypeName = inner });
            return innerType is null ? null : $"List<{innerType}>";
        }
        return element;
    }

    public static string DefaultDocumentPath(string projectRoot, AppIrDocument doc)
        => Path.Combine(projectRoot, (string.IsNullOrWhiteSpace(doc.Name) ? "App" : doc.Name) + ".appir.json");

    /// <summary>Saves the document and writes <see cref="SchemaFileName"/> next to it for editor validation.</summary>
    public static void Save(AppIrDocument doc, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, SchemaFileName), AppIrJsonSchema.Read());
        doc.JsonSchema ??= "./" + SchemaFileName;
        AppIrJson.Save(doc, path);
    }
}

public static class AppIrJsonSchema
{
    public static string Read()
    {
        using var stream = typeof(AppIrJsonSchema).Assembly.GetManifestResourceStream("St2Native.Core.AppIr.appir.schema.json")
                           ?? throw new InvalidOperationException("Embedded appir.schema.json is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
