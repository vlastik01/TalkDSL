using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using TalkDSL.Studio.ViewModels;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

/// <summary>
/// Completion for the Smalltalk editors: classes, messages, and names in scope.
/// Opens after two letters, or immediately with Ctrl+Space.
/// </summary>
static class TalkDslIntelliSense
{
    private static readonly string[] Keywords =
    [
        "self", "super", "true", "false", "nil", "yourself", "new", "not",
        "ifTrue:", "ifFalse:", "ifTrue:ifFalse:", "ifFalse:ifTrue:",
        "and:", "or:", "whileTrue:", "whileFalse:",
        "at:", "at:put:", "at:putImmutable:", "addImmutable:", "removeAtImmutable:",
        "value", "value:", "match:"
    ];

    public static void Attach(TextEditor editor, Func<SystemBrowserViewModel?> viewModel)
    {
        CompletionWindow? window = null;

        editor.TextArea.TextEntered += (_, e) =>
        {
            if (window != null) return;
            if (e.Text is not { Length: 1 } text || !IsIdentChar(text[0])) return;
            var (start, prefix) = ReadPrefix(editor);
            if (prefix.Length < 2 || IsInLiteral(editor, start)) return;
            window = Show(editor, viewModel(), start, prefix);
            if (window != null)
                window.Closed += (_, _) => window = null;
        };

        // After "selector: " offer the widget properties the receiver understands.
        editor.TextArea.TextEntering += (_, e) =>
        {
            if (window != null || e.Text != " ") return;
            var caret = editor.CaretOffset;
            if (caret == 0 || editor.Document.GetCharAt(caret - 1) != ':') return;
            window = Show(editor, viewModel(), caret, "");
            if (window != null)
                window.Closed += (_, _) => window = null;
        };

        editor.TextArea.KeyDown += (_, e) =>
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (!ctrl || e.Key != Key.Space) return;
            e.Handled = true;
            window?.Close();
            var (start, prefix) = ReadPrefix(editor);
            if (IsInLiteral(editor, start)) return;
            window = Show(editor, viewModel(), start, prefix);
            if (window != null)
                window.Closed += (_, _) => window = null;
        };
    }

    private static CompletionWindow? Show(TextEditor editor, SystemBrowserViewModel? vm, int start, string prefix)
    {
        var items = Collect(vm, prefix, ReceiverClass(editor, start));
        if (items.Count == 0) return null;

        var window = new CompletionWindow(editor.TextArea);
        window.StartOffset = start;
        window.EndOffset = editor.CaretOffset;
        foreach (var item in items)
            window.CompletionList.CompletionData.Add(item);
        window.Show();
        return window;
    }

    /// <summary>
    /// Widget class of the receiver of the message being typed: the nearest <c>ClassName new</c>
    /// before the caret in the same statement. Null when the receiver is not that simple.
    /// </summary>
    private static string? ReceiverClass(TextEditor editor, int start)
    {
        var text = editor.Document.Text;
        var from = Math.Max(0, start - 600);
        var slice = text.Substring(from, start - from);
        var stop = slice.LastIndexOfAny(['.', '[', '(', '|']);
        // A '(' may open the receiver itself: "(RaisedButton new" — keep scanning past it.
        if (stop >= 0 && slice[stop] == '(') stop = slice.LastIndexOfAny(['.', '[', '|'], stop);
        if (stop >= 0) slice = slice[(stop + 1)..];
        var matches = System.Text.RegularExpressions.Regex.Matches(slice, @"\b([A-Z][A-Za-z0-9_]*)\s+new\b");
        if (matches.Count == 0) return null;
        var name = matches[^1].Groups[1].Value;
        return BuiltInClassCatalog.IsWidgetClass(name) ? name : null;
    }

    private static List<TalkCompletion> Collect(SystemBrowserViewModel? vm, string prefix, string? receiverClass = null)
    {
        var items = new List<TalkCompletion>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string text, string description, double priority)
        {
            if (text.Length == 0 || !seen.Add(text)) return;
            if (prefix.Length > 0 && !text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
            items.Add(new TalkCompletion(text, description, priority));
        }

        // Receiver known: offer only what its class and superclasses understand, even with no prefix.
        if (receiverClass is not null)
        {
            for (var c = receiverClass; !string.IsNullOrEmpty(c); c = BuiltInClassCatalog.GetSuperclassName(c))
            {
                var spec = BuiltInClassCatalog.All.FirstOrDefault(s => s.Name == c);
                if (spec is null) break;
                foreach (var method in spec.Methods.Where(m => !m.IsClassSide))
                    Add(method.Selector, $"{c} — {method.Protocol}", 4);
                if (vm is not null)
                {
                    foreach (var method in vm.Workspace.AllMethods.Where(m => !m.IsClassSide && m.ClassName == c))
                        Add(method.Selector, $"{c} — {method.Protocol}", 4);
                }
            }
            Add("yourself", "keyword", 2);
            items.Sort((a, b) => string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase));
            return items;
        }

        foreach (var word in Keywords)
            Add(word, "keyword", 2);

        if (vm is not null)
        {
            var cls = vm.SelectedClass;
            if (cls is not null)
            {
                foreach (var name in cls.InstanceVariables)
                    Add(name, "instance variable", 3);
            }
            else
            {
                var spec = vm.SelectedClassItem?.BuiltInSpec;
                if (spec is not null)
                {
                    foreach (var name in spec.InstanceVariableNames.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        Add(name, "instance variable", 3);
                }
            }

            var method = vm.SelectedMethod;
            if (method is not null)
            {
                foreach (var name in method.Parameters)
                    Add(name, "argument", 3);
                foreach (var name in method.Temporaries)
                    Add(name, "temporary", 3);
            }

            foreach (var c in vm.Workspace.Classes)
                Add(c.Name, "class", 1.5);
        }

        foreach (var spec in BuiltInClassCatalog.All)
            Add(spec.Name, spec.IsWidget ? "widget" : "class", 1.5);

        // Messages are numerous. Offer them once there is a prefix, or the list hides the names above.
        if (prefix.Length > 0)
        {
            if (vm is not null)
            {
                foreach (var method in vm.Workspace.AllMethods)
                    Add(method.Selector, method.ClassName, 1);
            }

            foreach (var spec in BuiltInClassCatalog.All)
            {
                foreach (var method in spec.Methods)
                    Add(method.Selector, spec.Name, 1);
            }
        }

        items.Sort((a, b) =>
        {
            var byPriority = b.Priority.CompareTo(a.Priority);
            return byPriority != 0 ? byPriority : string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase);
        });
        if (items.Count > 80)
            items.RemoveRange(80, items.Count - 80);
        return items;
    }

    private static (int Start, string Prefix) ReadPrefix(TextEditor editor)
    {
        var doc = editor.Document;
        var offset = Math.Clamp(editor.CaretOffset, 0, doc.TextLength);
        var start = offset;
        while (start > 0 && IsIdentChar(doc.GetCharAt(start - 1)))
            start--;
        var prefix = start < offset ? doc.GetText(start, offset - start) : "";
        return (start, prefix);
    }

    private static bool IsInLiteral(TextEditor editor, int offset)
    {
        var doc = editor.Document;
        var line = doc.GetLineByOffset(Math.Clamp(offset, 0, doc.TextLength));
        var inString = false;
        var inComment = false;
        for (var i = line.Offset; i < offset && i < doc.TextLength; i++)
        {
            var ch = doc.GetCharAt(i);
            if (inString)
            {
                if (ch == '\'')
                {
                    if (i + 1 < offset && doc.GetCharAt(i + 1) == '\'') { i++; continue; }
                    inString = false;
                }
                continue;
            }
            if (inComment)
            {
                if (ch == '"') inComment = false;
                continue;
            }
            if (ch == '\'') inString = true;
            else if (ch == '"') inComment = true;
        }
        return inString || inComment;
    }

    private static bool IsIdentChar(char ch) => char.IsLetterOrDigit(ch) || ch == '_';

    private sealed class TalkCompletion : ICompletionData
    {
        public TalkCompletion(string text, string description, double priority)
        {
            Text = text;
            Description = description;
            Priority = priority;
        }

        public Avalonia.Media.IImage? Image => null;
        public string Text { get; }
        public object Content => Text;
        public object Description { get; }
        public double Priority { get; }

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            textArea.Document.Replace(completionSegment, Text);
        }
    }
}
