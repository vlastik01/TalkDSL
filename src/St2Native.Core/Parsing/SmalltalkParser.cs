using System.Text.RegularExpressions;
using St2Native.Core.Ast;

namespace St2Native.Core.Parsing;

public partial class SmalltalkParser
{
    public (List<ClassNode> Classes, List<MethodNode> Methods) ParseFile(string filePath)
    {
        var text = File.ReadAllText(filePath);
        var platform = DetectPlatform(filePath);
        var packageName = DetectPackageName(filePath, platform);
        return ParseSource(text, filePath, platform, packageName);
    }

    public (List<ClassNode> Classes, List<MethodNode> Methods) ParseSource(
        string text,
        string filePath = "<memory>",
        TargetPlatform platform = TargetPlatform.Shared,
        string packageName = "Shared")
    {
        var classes = new List<ClassNode>();
        var methods = new List<MethodNode>();

        var classRegex = new Regex(
            @"([A-Za-z_][A-Za-z0-9_.]*)\s+subclass:\s*#([A-Za-z_][A-Za-z0-9_]*)\s+instanceVariableNames:\s*'([^']*)'\s+classVariableNames:\s*'([^']*)'\s*\.",
            RegexOptions.Singleline);

        foreach (Match m in classRegex.Matches(text))
        {
            classes.Add(new ClassNode
            {
                SuperclassName = m.Groups[1].Value.Trim(),
                Name = m.Groups[2].Value.Trim(),
                InstanceVariables = m.Groups[3].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(),
                ClassVariables = m.Groups[4].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(),
                Platform = platform,
                PackageName = packageName,
                FilePath = filePath,
                StartLine = CountLines(text, m.Index),
                StartOffset = m.Index,
                EndOffset = m.Index + m.Length,
                RawSource = m.Value
            });
        }

        var methodHeaderRegex = new Regex(
            @"(?m)^([A-Za-z_][A-Za-z0-9_]*)\s+(class\s+)?>>\s*([^\[\r\n]+?)\s*\[",
            RegexOptions.Multiline);

        foreach (Match m in methodHeaderRegex.Matches(text))
        {
            var className = m.Groups[1].Value.Trim();
            var isClassSide = !string.IsNullOrWhiteSpace(m.Groups[2].Value);
            var header = m.Groups[3].Value.Trim();
            var openBracketIdx = m.Index + m.Length - 1;
            var closeBracketIdx = FindMatchingBracket(text, openBracketIdx);
            if (closeBracketIdx < 0) continue;

            var innerBody = text.Substring(openBracketIdx + 1, closeBracketIdx - openBracketIdx - 1);
            var protocol = "as yet unclassified";
            var protoMatch = Regex.Match(innerBody, @"<protocol:\s*'([^']+)'\s*>");
            if (protoMatch.Success)
            {
                protocol = protoMatch.Groups[1].Value.Trim();
                innerBody = innerBody.Remove(protoMatch.Index, protoMatch.Length);
            }

            var temporaries = new List<string>();
            var tempMatch = Regex.Match(innerBody, @"^\s*\|([^|]+)\|");
            if (tempMatch.Success)
            {
                temporaries = tempMatch.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                innerBody = innerBody.Remove(tempMatch.Index, tempMatch.Length);
            }

            var (selector, parameters) = ParseSelectorAndParams(header);
            var endOffset = closeBracketIdx + 1;

            methods.Add(new MethodNode
            {
                ClassName = className,
                IsClassSide = isClassSide,
                Selector = selector,
                Parameters = parameters,
                Protocol = protocol,
                Temporaries = temporaries,
                BodySource = innerBody.Trim(),
                RawSource = text.Substring(m.Index, endOffset - m.Index),
                Platform = platform,
                PackageName = packageName,
                FilePath = filePath,
                StartLine = CountLines(text, m.Index),
                StartOffset = m.Index,
                EndOffset = endOffset
            });
        }

        return (classes, methods);
    }

    private static (string Selector, List<string> Params) ParseSelectorAndParams(string header)
    {
        header = header.Trim();
        if (!header.Contains(':'))
        {
            var tokens = header.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 2)
                return (tokens[0], new List<string> { tokens[1] });
            return (header, new List<string>());
        }

        var selector = "";
        var parameters = new List<string>();
        var matches = Regex.Matches(header, @"([A-Za-z_][A-Za-z0-9_]*:)\s*([A-Za-z_][A-Za-z0-9_]*)");
        foreach (Match m in matches)
        {
            selector += m.Groups[1].Value;
            parameters.Add(m.Groups[2].Value);
        }
        return (selector, parameters);
    }

    private static int FindMatchingBracket(string text, int openIndex)
    {
        int depth = 0;
        bool inString = false;
        for (int i = openIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\'')
            {
                if (inString && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    i++;
                    continue;
                }
                inString = !inString;
                continue;
            }
            if (inString) continue;
            if (c == '"')
            {
                i++;
                while (i < text.Length && text[i] != '"')
                    i++;
                continue;
            }
            if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    private static int CountLines(string text, int index)
    {
        int lines = 1;
        for (int i = 0; i < index && i < text.Length; i++)
            if (text[i] == '\n') lines++;
        return lines;
    }

    public static TargetPlatform DetectPlatform(string filePath)
    {
        var lower = filePath.Replace('\\', '/').ToLowerInvariant();
        if (lower.EndsWith(".ios.st") || lower.Contains("/ios/")) return TargetPlatform.iOS;
        if (lower.EndsWith(".android.st") || lower.Contains("/android/")) return TargetPlatform.Android;
        if (lower.EndsWith(".macos.st") || lower.Contains("/macos/")) return TargetPlatform.macOS;
        if (lower.EndsWith(".win.st") || lower.EndsWith(".windows.st") || lower.Contains("/windows/")) return TargetPlatform.Windows;
        if (lower.EndsWith(".desktop.st") || lower.Contains("/desktop/")) return TargetPlatform.CSharpDesktop;
        if (lower.EndsWith(".cs.st") || lower.Contains("/csharp/")) return TargetPlatform.CSharp;
        return TargetPlatform.Shared;
    }

    public static string DetectPackageName(string filePath, TargetPlatform platform)
    {
        var norm = filePath.Replace('\\', '/');
        if (platform != TargetPlatform.Shared)
            return $"Platforms.{platform}";

        var fileName = Path.GetFileNameWithoutExtension(norm);
        return string.IsNullOrWhiteSpace(fileName) ? "Shared" : fileName;
    }
}
