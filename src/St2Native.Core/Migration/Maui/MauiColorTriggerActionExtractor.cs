using System.Globalization;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Endpoints of a MAUI <c>Trigger.EnterActions</c> / <c>ExitActions</c> color tween
/// (e.g. <c>FadeTriggerAction</c>): the background each action animates to, plus length and easing.
/// </summary>
public sealed record MauiColorTriggerActionSpec(
    string EnterBackground,
    string ExitBackground,
    int Ms,
    string Easing);

/// <summary>
/// Reads a custom <c>TriggerAction&lt;VisualElement&gt;</c> that calls
/// <c>sender.Animate(…, new Animation(d =&gt; sender.BackgroundColor = Color.FromRgb(…, val, …)), length: N, easing: Easing.X)</c>
/// so remigrate emits <c>animateOnFocus:</c> / <c>animateOnBlur:</c> colorTo specs with the app's own colors.
/// </summary>
public static class MauiColorTriggerActionExtractor
{
    /// <summary>MAUI WorkingWithTriggers FadeTriggerAction: <c>Color.FromRgb(1, val, 1)</c>, 1000 ms Linear.</summary>
    public static readonly MauiColorTriggerActionSpec SampleFadeDefault = new("#FF00FF", "#FFFFFF", 1000, "Linear");

    private static readonly Regex FromRgbRx = new(
        @"Color\.FromRgba?\(\s*([^,()]+)\s*,\s*([^,()]+)\s*,\s*([^,()]+)\s*(?:,\s*[^,()]+\s*)?\)",
        RegexOptions.Compiled);

    private static readonly Regex LengthRx = new(@"length\s*:\s*(\d+)", RegexOptions.Compiled);
    private static readonly Regex EasingRx = new(@"Easing\.(\w+)", RegexOptions.Compiled);

    /// <summary>
    /// <paramref name="enterAttrs"/> / <paramref name="exitAttrs"/> are the XAML attributes of the
    /// EnterActions / ExitActions elements (e.g. <c>StartsFrom="0"</c>).
    /// </summary>
    public static MauiColorTriggerActionSpec Resolve(
        string? rootDirectory,
        string className,
        IReadOnlyDictionary<string, string> enterAttrs,
        IReadOnlyDictionary<string, string> exitAttrs)
    {
        var source = FindClassSource(rootDirectory, className);
        return source is null
            ? SampleFadeDefault
            : Parse(source, enterAttrs, exitAttrs) ?? SampleFadeDefault;
    }

    public static MauiColorTriggerActionSpec? Parse(
        string source,
        IReadOnlyDictionary<string, string> enterAttrs,
        IReadOnlyDictionary<string, string> exitAttrs)
    {
        var rgb = FromRgbRx.Match(source);
        if (!rgb.Success)
            return null;
        var args = new[] { rgb.Groups[1].Value.Trim(), rgb.Groups[2].Value.Trim(), rgb.Groups[3].Value.Trim() };
        var tweenVar = args.FirstOrDefault(a => !TryNumber(a, out _));
        if (tweenVar is null || !Regex.IsMatch(tweenVar, @"^[A-Za-z_]\w*$"))
            return null;

        var ms = LengthRx.Match(source) is { Success: true } lm
            ? int.Parse(lm.Groups[1].Value, CultureInfo.InvariantCulture)
            : 250;
        var easing = EasingRx.Match(source) is { Success: true } em ? em.Groups[1].Value : "Linear";

        var enterEnd = EndValue(source, tweenVar, enterAttrs, fallback: 1);
        var exitEnd = EndValue(source, tweenVar, exitAttrs, fallback: 0);
        return new MauiColorTriggerActionSpec(
            ColorAt(args, tweenVar, enterEnd),
            ColorAt(args, tweenVar, exitEnd),
            ms,
            easing);
    }

    /// <summary>
    /// Value of the tween variable when <c>d</c> reaches 1.
    /// <c>var val = StartsFrom == 1 ? d : 1 - d;</c> → 1 when the XAML attribute equals 1, else 0.
    /// </summary>
    private static double EndValue(
        string source,
        string tweenVar,
        IReadOnlyDictionary<string, string> attrs,
        double fallback)
    {
        var ternary = Regex.Match(
            source,
            $@"\b{Regex.Escape(tweenVar)}\s*=\s*(\w+)\s*==\s*([\d.]+)\s*\?\s*(\w+)\s*:\s*1\s*-\s*\3\b");
        if (ternary.Success)
        {
            var prop = ternary.Groups[1].Value;
            if (attrs.TryGetValue(prop, out var raw) && TryNumber(raw, out var actual) &&
                TryNumber(ternary.Groups[2].Value, out var expected))
                return Math.Abs(actual - expected) < 1e-9 ? 1 : 0;
            return fallback;
        }
        if (Regex.IsMatch(source, $@"\b{Regex.Escape(tweenVar)}\s*=\s*1\s*-\s*\w+\s*;"))
            return 0;
        return fallback;
    }

    private static string ColorAt(string[] args, string tweenVar, double t)
    {
        var unit = args.All(a => a == tweenVar || (TryNumber(a, out var n) && n <= 1));
        byte Channel(string a)
        {
            var v = a == tweenVar ? t : (TryNumber(a, out var n) ? n : 0);
            var scaled = unit ? v * 255 : v * (a == tweenVar ? 255 : 1);
            return (byte)Math.Clamp(Math.Round(scaled), 0, 255);
        }
        return $"#{Channel(args[0]):X2}{Channel(args[1]):X2}{Channel(args[2]):X2}";
    }

    private static bool TryNumber(string raw, out double value)
        => double.TryParse(raw.Trim().TrimEnd('f', 'F', 'd', 'D'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static string? FindClassSource(string? rootDirectory, string className)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
            return null;
        var classRx = new Regex($@"\bclass\s+{Regex.Escape(className)}\b");
        foreach (var file in Directory.EnumerateFiles(rootDirectory, "*.cs", SearchOption.AllDirectories))
        {
            var sep = Path.DirectorySeparatorChar;
            if (file.Contains($"{sep}bin{sep}", StringComparison.Ordinal) ||
                file.Contains($"{sep}obj{sep}", StringComparison.Ordinal))
                continue;
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }
            if (classRx.IsMatch(text))
                return text;
        }
        return null;
    }
}
