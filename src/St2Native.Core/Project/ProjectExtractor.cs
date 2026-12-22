using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Interpreter;

namespace St2Native.Core.Project;

public class ProjectExtractor
{
    private static readonly HashSet<string> BuiltInGlobals = new(StringComparer.Ordinal)
    {
        "SmalltalkObject", "SmalltalkMVUApp", "TalkDSLProject",
        "Task", "Cmd", "Sub", "Transition",
        "Option", "Result", "ComputationBuilder", "OptionBuilder", "ResultBuilder", "ListBuilder",
        "View", "Layout",
        "VerticalStack", "HorizontalStack", "ResponsiveStack", "Card", "ScrollView", "Flyout",
        "ListView", "TextField", "Switch", "Label", "Button", "Image", "Spacer",
        "Theme", "Screen", "Asset", "File", "Http", "Launcher", "Json", "Transcript",
        "DateTime", "Console", "Math", "OperatingSystem", "Convert", "Encoding", "SHA256"
    };

    public static List<TalkDSLProjectDefinition> DiscoverProjects(
        IReadOnlyList<ClassNode> allClasses,
        IReadOnlyList<MethodNode> allMethods,
        SmalltalkInterpreter interpreter)
    {
        var projects = new List<TalkDSLProjectDefinition>();
        var projectClasses = allClasses
            .Where(c => c.SuperclassName == "TalkDSLProject")
            .ToList();

        foreach (var projCls in projectClasses)
        {
            var def = new TalkDSLProjectDefinition
            {
                ProjectClassName = projCls.Name,
                Name = projCls.Name.EndsWith("Project") ? projCls.Name[..^7] : projCls.Name,
                SourceFilePath = projCls.FilePath
            };

            try
            {
                var specResult = interpreter.Evaluate($"{projCls.Name} spec");
                if (specResult is IDictionary<object, object?> dict)
                {
                    if (TryGetDictValue(dict, "name") is string n && !string.IsNullOrWhiteSpace(n))
                        def.Name = n;
                    if (TryGetDictValue(dict, "entryClass") is string ec)
                        def.EntryClass = ec.TrimStart('#');
                    if (TryGetDictValue(dict, "packages") is IEnumerable<object?> pkgs)
                        def.Packages = pkgs.Select(p => p?.ToString()?.TrimStart('#') ?? "").Where(s => s.Length > 0).ToList();
                    if (TryGetDictValue(dict, "targets") is IEnumerable<object?> tgts)
                        def.Targets = tgts.Select(t => t?.ToString()?.TrimStart('#') ?? "").Where(s => s.Length > 0).ToList();
                    if (TryGetDictValue(dict, "excludeProtocols") is IEnumerable<object?> ex)
                        def.ExcludeProtocols = ex.Select(e => e?.ToString()?.TrimStart('#') ?? "").Where(s => s.Length > 0).ToList();
                    if (TryGetDictValue(dict, "interopLibraries") is IEnumerable<object?> libs)
                        def.InteropLibraries = libs.Select(l => l?.ToString()?.TrimStart('#') ?? "").Where(s => s.Length > 0).ToList();
                    if (TryGetDictValue(dict, "assets") is IEnumerable<object?> assets)
                        def.Assets = assets.Select(a => a?.ToString()?.TrimStart('#') ?? "").Where(s => s.Length > 0).ToList();
                }
            }
            catch
            {
            }

            projects.Add(def);
        }

        return projects;
    }

    private static object? TryGetDictValue(IDictionary<object, object?> dict, string key)
    {
        foreach (var kv in dict)
        {
            var k = kv.Key?.ToString()?.TrimStart('#');
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                if (kv.Value is StSymbol sym) return sym.Name;
                return kv.Value;
            }
        }
        return null;
    }

    public static ResolvedProjectSpec Extract(
        TalkDSLProjectDefinition definition,
        IReadOnlyList<ClassNode> allClasses,
        IReadOnlyList<MethodNode> allMethods,
        SelectorMapper mapper,
        string projectRoot)
    {
        var resolved = new ResolvedProjectSpec { Definition = definition };

        var candidateClasses = allClasses
            .Where(c => c.SuperclassName != "TalkDSLProject" && c.Name != "TalkDSLProject")
            .ToList();

        var classByName = candidateClasses
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => g.First());

        var excludedProtocols = new HashSet<string>(definition.ExcludeProtocols, StringComparer.OrdinalIgnoreCase)
        {
            // Style sheets are applied by the Live host only; native targets keep the values written in view code.
            "ui-styles"
        };
        var reachableClassNames = new HashSet<string>(StringComparer.Ordinal);
        var workQueue = new Queue<string>();

        void EnqueueClass(string className, string reason)
        {
            if (string.IsNullOrWhiteSpace(className) || BuiltInGlobals.Contains(className))
                return;
            if (!classByName.ContainsKey(className))
                return;
            if (reachableClassNames.Add(className))
            {
                workQueue.Enqueue(className);
                resolved.Diagnostics.Add(new ExtractionDiagnostic
                {
                    Kind = "Included",
                    Item = $"Class #{className}",
                    Reason = reason
                });
            }
        }

        if (!string.IsNullOrWhiteSpace(definition.EntryClass))
            EnqueueClass(definition.EntryClass, "Project entryClass root");

        foreach (var pkg in definition.Packages)
        {
            foreach (var cls in candidateClasses.Where(c =>
                string.Equals(c.PackageName, pkg, StringComparison.OrdinalIgnoreCase)))
            {
                EnqueueClass(cls.Name, $"Included via package '{pkg}'");
            }
        }

        var referencedExternalReceivers = new HashSet<string>(StringComparer.Ordinal);
        var referencedAssets = new HashSet<string>(definition.Assets, StringComparer.OrdinalIgnoreCase);

        while (workQueue.Count > 0)
        {
            var currentName = workQueue.Dequeue();
            if (!classByName.TryGetValue(currentName, out var cls))
                continue;

            if (!string.IsNullOrWhiteSpace(cls.SuperclassName))
                EnqueueClass(cls.SuperclassName, $"Superclass of #{cls.Name}");

            var classMethods = allMethods.Where(m =>
                m.ClassName == cls.Name &&
                !excludedProtocols.Contains(m.Protocol));

            foreach (var method in classMethods)
            {
                var cleanCode = StripCommentsAndStrings(method.BodySource);

                foreach (Match idMatch in Regex.Matches(cleanCode, @"\b([A-Z][A-Za-z0-9_]*)\b"))
                {
                    var ident = idMatch.Groups[1].Value;
                    if (classByName.ContainsKey(ident))
                        EnqueueClass(ident, $"Referenced in {method.ClassName}>>{method.Selector}");
                    else
                        referencedExternalReceivers.Add(ident);
                }

                foreach (Match symMatch in Regex.Matches(method.BodySource, @"#([A-Z][A-Za-z0-9_]*)\b"))
                {
                    var symName = symMatch.Groups[1].Value;
                    if (classByName.ContainsKey(symName))
                        EnqueueClass(symName, $"Symbol reference in {method.ClassName}>>{method.Selector}");
                }

                foreach (Match assetMatch in Regex.Matches(method.BodySource, @"Asset\s+[a-zA-Z]+:\s*'([^']+)'"))
                {
                    referencedAssets.Add(assetMatch.Groups[1].Value);
                }

                // Remote image URLs whose leaf matches a bundled file under Assets/ (e.g. aka.ms/campus.jpg -> campus.jpg).
                foreach (Match urlImgMatch in Regex.Matches(method.BodySource, @"https?://[^\s'""]+/([^/'""?]+\.(?:png|jpe?g|webp|gif))", RegexOptions.IgnoreCase))
                {
                    referencedAssets.Add(urlImgMatch.Groups[1].Value);
                }
            }
        }

        foreach (var cls in candidateClasses)
        {
            if (reachableClassNames.Contains(cls.Name))
            {
                var keptMethods = allMethods
                    .Where(m => m.ClassName == cls.Name && !excludedProtocols.Contains(m.Protocol))
                    .ToList();

                var prunedForClass = allMethods
                    .Where(m => m.ClassName == cls.Name && excludedProtocols.Contains(m.Protocol))
                    .ToList();

                foreach (var pm in prunedForClass)
                {
                    resolved.PrunedMethods.Add($"{pm.ClassName}>>{pm.Selector} [{pm.Protocol}]");
                    resolved.Diagnostics.Add(new ExtractionDiagnostic
                    {
                        Kind = "Pruned",
                        Item = $"Method {pm.ClassName}>>{pm.Selector}",
                        Reason = $"Excluded protocol '{pm.Protocol}'"
                    });
                }

                // Package membership can pull in scratchpad classes whose methods are all excluded.
                if (keptMethods.Count == 0
                    && prunedForClass.Count > 0
                    && !string.Equals(cls.Name, definition.EntryClass, StringComparison.Ordinal))
                {
                    resolved.PrunedClasses.Add(cls.Name);
                    resolved.Diagnostics.RemoveAll(d =>
                        d.Kind == "Included" && d.Item == $"Class #{cls.Name}");
                    resolved.Diagnostics.Add(new ExtractionDiagnostic
                    {
                        Kind = "Pruned",
                        Item = $"Class #{cls.Name}",
                        Reason = "Every method belongs to an excluded protocol"
                    });
                    continue;
                }

                resolved.Classes.Add(new ClassNode
                {
                    Name = cls.Name,
                    SuperclassName = cls.SuperclassName,
                    PackageName = cls.PackageName,
                    Platform = cls.Platform,
                    InstanceVariables = new List<string>(cls.InstanceVariables),
                    ClassVariables = new List<string>(cls.ClassVariables),
                    FilePath = cls.FilePath,
                    StartLine = cls.StartLine,
                    StartOffset = cls.StartOffset,
                    EndOffset = cls.EndOffset,
                    RawSource = cls.RawSource,
                    Methods = keptMethods
                });
                resolved.Methods.AddRange(keptMethods);
            }
            else
            {
                resolved.PrunedClasses.Add(cls.Name);
                resolved.Diagnostics.Add(new ExtractionDiagnostic
                {
                    Kind = "Pruned",
                    Item = $"Class #{cls.Name}",
                    Reason = $"Unreachable from entryClass #{definition.EntryClass}"
                });
            }
        }

        var explicitLibs = new HashSet<string>(definition.InteropLibraries, StringComparer.OrdinalIgnoreCase);
        var mappedTypesForReferencedReceivers = mapper.Config.Mappings
            .Where(m => referencedExternalReceivers.Contains(m.ReceiverType))
            .Select(m => m.ReceiverType)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var lib in mapper.Config.Libraries)
        {
            bool explicitlyListed = explicitLibs.Contains(lib.Name);
            bool matchedByCode = mappedTypesForReferencedReceivers.Any(rt =>
                lib.Name.Contains(rt, StringComparison.OrdinalIgnoreCase) ||
                lib.Imports.Any(imp => imp.Contains(rt, StringComparison.OrdinalIgnoreCase)) ||
                (rt == "PricingEngine" && lib.Name.Contains("NativeAot", StringComparison.OrdinalIgnoreCase)) ||
                (rt == "OfflineSyncEngine" && lib.Name.Contains("Sync", StringComparison.OrdinalIgnoreCase)) ||
                (rt == "BiometricVault" && lib.Name.Contains("Crypto", StringComparison.OrdinalIgnoreCase)));

            if (explicitlyListed || matchedByCode)
            {
                resolved.RequiredLibraries.Add(lib);
                resolved.Diagnostics.Add(new ExtractionDiagnostic
                {
                    Kind = "Library",
                    Item = $"{lib.Name} ({lib.Kind})",
                    Reason = explicitlyListed ? "Declared in project interopLibraries" : "Referenced by extracted Smalltalk code"
                });
            }
        }

        foreach (var asset in referencedAssets.OrderBy(a => a))
        {
            resolved.ResolvedAssets.Add(asset);
            resolved.Diagnostics.Add(new ExtractionDiagnostic
            {
                Kind = "Asset",
                Item = asset,
                Reason = "Referenced by project spec or Asset lookup"
            });
        }

        resolved.UsesAsync = resolved.Methods.Any(m =>
        {
            if (string.Equals(m.Selector, "subscriptions:", StringComparison.Ordinal))
                return true;
            var clean = StripCommentsAndStrings(m.BodySource);
            return Regex.IsMatch(clean, @"\b(Task|Cmd|Sub|Http|Transition)\b")
                || clean.Contains("withCmd:", StringComparison.Ordinal);
        });

        if (resolved.UsesAsync)
        {
            resolved.Diagnostics.Add(new ExtractionDiagnostic
            {
                Kind = "Async",
                Item = "TalkDSL-Async Runtime",
                Reason = "Referenced Task, Cmd, Sub, Http, withCmd:, or subscriptions: in extracted methods"
            });
        }

        return resolved;
    }

    private static string StripCommentsAndStrings(string code)
    {
        var noComments = Regex.Replace(code, "\"[^\"]*\"", " ");
        var noStrings = Regex.Replace(noComments, "'[^']*'", " ");
        return noStrings;
    }
}
