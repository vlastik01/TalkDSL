using System.Globalization;
using System.Text;

namespace St2Native.Core.AppIrBridge;

/// <summary>
/// Syntax tree for TalkDSL method bodies, used to lift `.st` into AppIr and to prove that
/// printing AppIr back yields the same tree (see <see cref="StSyntax.Dump"/>).
/// </summary>
public abstract record StxNode;

public enum StxLiteralKind { Integer, Float, String, Symbol, Character, True, False, Nil }

public sealed record StxLiteral(StxLiteralKind Kind, string Text) : StxNode;

/// <summary><c>#( ... )</c>. Elements are literals or nested literal arrays.</summary>
public sealed record StxLiteralArray(IReadOnlyList<StxNode> Elements) : StxNode;

/// <summary><c>#{ a. b }</c> dictionary literal; items are usually <c>key -&gt; value</c> binaries.</summary>
public sealed record StxDictionary(IReadOnlyList<StxNode> Items) : StxNode;

/// <summary><c>{ a. b }</c> dynamic array.</summary>
public sealed record StxBraceArray(IReadOnlyList<StxNode> Items) : StxNode;

public sealed record StxVariable(string Name) : StxNode;

public sealed record StxAssign(string Name, StxNode Value) : StxNode;

public sealed record StxReturn(StxNode Value) : StxNode;

/// <summary>A unary, binary or keyword send. <see cref="Selector"/> is the full selector (<c>at:put:</c>).</summary>
public sealed record StxSend(StxNode Receiver, string Selector, IReadOnlyList<StxNode> Arguments) : StxNode;

public sealed record StxMessage(string Selector, IReadOnlyList<StxNode> Arguments);

/// <summary><c>receiver m1; m2; m3</c>: every message goes to <see cref="Receiver"/>.</summary>
public sealed record StxCascade(StxNode Receiver, IReadOnlyList<StxMessage> Messages) : StxNode;

public sealed record StxBlock(IReadOnlyList<string> Parameters, IReadOnlyList<string> Temporaries, IReadOnlyList<StxNode> Statements) : StxNode;

/// <summary>A method body: pragmas, temporaries and statements.</summary>
public sealed record StxBody(IReadOnlyList<string> Pragmas, IReadOnlyList<string> Temporaries, IReadOnlyList<StxNode> Statements, bool HasComments);

public sealed class StxParseException(string message) : Exception(message);

public static class StSyntax
{
    public static bool TryParseBody(string source, out StxBody? body, out string? error)
    {
        try
        {
            body = new Parser(source).ParseBody();
            error = null;
            return true;
        }
        catch (StxParseException ex)
        {
            body = null;
            error = ex.Message;
            return false;
        }
    }

    public static bool TryParseExpression(string source, out StxNode? node, out string? error)
    {
        if (!TryParseBody(source, out var body, out error) || body is null)
        {
            node = null;
            return false;
        }
        if (body.Pragmas.Count > 0 || body.Temporaries.Count > 0 || body.Statements.Count != 1)
        {
            node = null;
            error = "Expected a single expression.";
            return false;
        }
        node = body.Statements[0];
        return true;
    }

    /// <summary>Canonical, formatting-independent text of a tree. Two trees are equal when their dumps are.</summary>
    public static string Dump(StxNode node)
    {
        var sb = new StringBuilder();
        DumpInto(sb, node);
        return sb.ToString();
    }

    public static string Dump(StxBody body)
    {
        var sb = new StringBuilder();
        sb.Append("body[");
        sb.Append(string.Join(",", body.Pragmas)).Append("|");
        sb.Append(string.Join(",", body.Temporaries)).Append("|");
        foreach (var s in body.Statements)
        {
            DumpInto(sb, s);
            sb.Append(';');
        }
        sb.Append(']');
        return sb.ToString();
    }

    private static void DumpInto(StringBuilder sb, StxNode node)
    {
        switch (node)
        {
            case StxLiteral lit:
                sb.Append("lit(").Append(lit.Kind).Append(':').Append(lit.Kind == StxLiteralKind.Float ? NormalizeFloat(lit.Text) : lit.Text).Append(')');
                break;
            case StxLiteralArray arr:
                sb.Append("arr(");
                foreach (var e in arr.Elements) { DumpInto(sb, e); sb.Append(' '); }
                sb.Append(')');
                break;
            case StxDictionary dict:
                sb.Append("dict(");
                foreach (var e in dict.Items) { DumpInto(sb, e); sb.Append('.'); }
                sb.Append(')');
                break;
            case StxBraceArray brace:
                sb.Append("brace(");
                foreach (var e in brace.Items) { DumpInto(sb, e); sb.Append('.'); }
                sb.Append(')');
                break;
            case StxVariable v:
                sb.Append("var(").Append(v.Name).Append(')');
                break;
            case StxAssign a:
                sb.Append("assign(").Append(a.Name).Append(',');
                DumpInto(sb, a.Value);
                sb.Append(')');
                break;
            case StxReturn r:
                sb.Append("ret(");
                DumpInto(sb, r.Value);
                sb.Append(')');
                break;
            case StxSend send:
                sb.Append("send(");
                DumpInto(sb, send.Receiver);
                sb.Append(',').Append(send.Selector);
                foreach (var arg in send.Arguments) { sb.Append(','); DumpInto(sb, arg); }
                sb.Append(')');
                break;
            case StxCascade cascade:
                sb.Append("cascade(");
                DumpInto(sb, cascade.Receiver);
                foreach (var m in cascade.Messages)
                {
                    sb.Append(';').Append(m.Selector);
                    foreach (var arg in m.Arguments) { sb.Append(','); DumpInto(sb, arg); }
                }
                sb.Append(')');
                break;
            case StxBlock block:
                sb.Append("block(").Append(string.Join(",", block.Parameters)).Append('|').Append(string.Join(",", block.Temporaries)).Append('|');
                foreach (var s in block.Statements) { DumpInto(sb, s); sb.Append(';'); }
                sb.Append(')');
                break;
            default:
                throw new InvalidOperationException($"Unknown syntax node {node.GetType().Name}.");
        }
    }

    private static string NormalizeFloat(string text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            ? d.ToString("R", CultureInfo.InvariantCulture)
            : text;

    // ---------------------------------------------------------------- printing

    public static string Print(StxNode node, int indent = 0) => new Printer().Expr(node, indent, Context.Statement);

    public static string PrintStatements(IReadOnlyList<string> temporaries, IReadOnlyList<StxNode> statements, int indent)
    {
        var pad = new string(' ', indent * 4);
        var sb = new StringBuilder();
        if (temporaries.Count > 0)
            sb.Append(pad).Append("| ").Append(string.Join(" ", temporaries)).AppendLine(" |");
        for (int i = 0; i < statements.Count; i++)
        {
            var text = Print(statements[i], indent);
            // The C# emitter lowers a bare conditional statement to a discarded value; parenthesized, it keeps the value.
            if (statements[i] is StxSend { Selector: "ifTrue:ifFalse:" or "ifFalse:ifTrue:" or "ifTrue:" or "ifFalse:" })
                text = "(" + text + ")";
            sb.Append(pad).Append(text);
            sb.AppendLine(i < statements.Count - 1 ? "." : string.Empty);
        }
        return sb.ToString();
    }

    private enum Context { Statement, Receiver, BinaryArgument, KeywordArgument }

    private sealed class Printer
    {
        public string Expr(StxNode node, int indent, Context context)
        {
            var text = Raw(node, indent);
            return NeedsParens(node, context) ? "(" + text + ")" : text;
        }

        private static bool NeedsParens(StxNode node, Context context) => node switch
        {
            StxCascade or StxAssign => context != Context.Statement,
            StxSend send => context switch
            {
                Context.Statement => false,
                Context.Receiver => IsKeyword(send.Selector) || IsBinary(send.Selector),
                // Arguments are always parenthesized, matching generated TalkDSL that downstream tools expect.
                Context.BinaryArgument => true,
                Context.KeywordArgument => true,
                _ => false
            },
            StxLiteral { Kind: StxLiteralKind.Integer or StxLiteralKind.Float } lit when lit.Text.StartsWith('-') => context == Context.Receiver,
            _ => false
        };

        private string Raw(StxNode node, int indent)
        {
            var pad = new string(' ', (indent + 1) * 4);
            switch (node)
            {
                case StxLiteral lit:
                    return lit.Kind switch
                    {
                        StxLiteralKind.String => "'" + lit.Text.Replace("'", "''") + "'",
                        StxLiteralKind.Symbol => IsPlainSymbol(lit.Text) ? "#" + lit.Text : "#'" + lit.Text.Replace("'", "''") + "'",
                        StxLiteralKind.Character => "$" + lit.Text,
                        StxLiteralKind.True => "true",
                        StxLiteralKind.False => "false",
                        StxLiteralKind.Nil => "nil",
                        _ => lit.Text
                    };
                case StxLiteralArray arr:
                    return "#( " + string.Join(" ", arr.Elements.Select(LiteralArrayElement)) + (arr.Elements.Count > 0 ? " )" : ")");
                case StxDictionary dict:
                    if (dict.Items.Count == 0) return "#{ }";
                    return "#{\n" + string.Join(".\n", dict.Items.Select(i => pad + Expr(i, indent + 1, Context.Statement))) + "\n" + new string(' ', indent * 4) + "}";
                case StxBraceArray brace:
                    return "{ " + string.Join(". ", brace.Items.Select(i => Expr(i, indent, Context.Statement))) + " }";
                case StxVariable v:
                    return v.Name;
                case StxAssign a:
                    return a.Name + " := " + Expr(a.Value, indent, Context.Statement);
                case StxReturn r:
                    return "^ " + Expr(r.Value, indent, Context.Statement);
                case StxSend send:
                    return Send(send.Receiver, send.Selector, send.Arguments, indent);
                case StxCascade cascade:
                {
                    var first = cascade.Messages[0];
                    var head = Send(cascade.Receiver, first.Selector, first.Arguments, indent);
                    var rest = cascade.Messages.Skip(1).Select(m => pad + Message(m.Selector, m.Arguments, indent + 1));
                    return head + ";\n" + string.Join(";\n", rest);
                }
                case StxBlock block:
                {
                    var head = new StringBuilder("[");
                    if (block.Parameters.Count > 0)
                        head.Append(' ').Append(string.Join(" ", block.Parameters.Select(p => ":" + p))).Append(" |");
                    if (block.Statements.Count == 0 && block.Temporaries.Count == 0)
                        return head.Append(" ]").ToString();
                    if (block.Temporaries.Count == 0 && block.Statements.Count == 1)
                    {
                        var single = Expr(block.Statements[0], indent, Context.Statement);
                        if (!single.Contains('\n'))
                            return head.Append(' ').Append(single).Append(" ]").ToString();
                    }
                    head.Append('\n');
                    head.Append(PrintStatements(block.Temporaries, block.Statements, indent + 1));
                    head.Append(new string(' ', indent * 4)).Append(']');
                    return head.ToString();
                }
                default:
                    throw new InvalidOperationException($"Unknown syntax node {node.GetType().Name}.");
            }
        }

        private string LiteralArrayElement(StxNode node) => node switch
        {
            StxLiteralArray nested => "( " + string.Join(" ", nested.Elements.Select(LiteralArrayElement)) + (nested.Elements.Count > 0 ? " )" : ")"),
            StxDictionary dict => "#{ " + string.Join(". ", dict.Items.Select(i => Expr(i, 0, Context.Statement))) + " }",
            _ => Raw(node, 0)
        };

        private string Send(StxNode receiver, string selector, IReadOnlyList<StxNode> args, int indent)
            => Expr(receiver, indent, Context.Receiver) + " " + Message(selector, args, indent);

        private string Message(string selector, IReadOnlyList<StxNode> args, int indent)
        {
            if (args.Count == 0) return selector;
            if (IsBinary(selector)) return selector + " " + Expr(args[0], indent, Context.BinaryArgument);
            var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(parts[i]).Append(": ").Append(Expr(args[i], indent, Context.KeywordArgument));
            }
            return sb.ToString();
        }
    }

    public static bool IsKeyword(string selector) => selector.EndsWith(':');

    public static bool IsBinary(string selector) => selector.Length > 0 && IsBinaryChar(selector[0]);

    private static bool IsBinaryChar(char c) => "+-*/\\<>=~@%|&?,".IndexOf(c) >= 0;

    private static bool IsPlainSymbol(string text)
    {
        if (text.Length == 0) return false;
        if (text.All(IsBinaryChar)) return true;
        if (!(char.IsLetter(text[0]) || text[0] == '_')) return false;
        return text.All(c => char.IsLetterOrDigit(c) || c == '_' || c == ':');
    }

    // ---------------------------------------------------------------- parsing

    private enum TokenKind { Identifier, Keyword, Binary, Integer, Float, String, Symbol, Character, LiteralArrayOpen, DictionaryOpen, Assign, Caret, Period, Semicolon, Colon, LParen, RParen, LBracket, RBracket, LBrace, RBrace, End }

    private readonly record struct Token(TokenKind Kind, string Text, int Position);

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _pos;
        private readonly bool _hasComments;

        public Parser(string source)
        {
            (_tokens, _hasComments) = Tokenize(source);
        }

        private Token Peek(int offset = 0) => _tokens[Math.Min(_pos + offset, _tokens.Count - 1)];

        private Token Next() => _tokens[_pos++];

        private Token Expect(TokenKind kind)
        {
            var t = Peek();
            if (t.Kind != kind)
                throw new StxParseException($"Expected {kind} at {t.Position}, got '{t.Text}'.");
            return Next();
        }

        public StxBody ParseBody()
        {
            var pragmas = new List<string>();
            while (Peek().Kind == TokenKind.Binary && Peek().Text == "<")
                pragmas.Add(ParsePragma());
            var temps = ParseTemporaries();
            var statements = ParseStatements(TokenKind.End, temps);
            Expect(TokenKind.End);
            return new StxBody(pragmas, temps, statements, _hasComments);
        }

        private string ParsePragma()
        {
            Next();
            var sb = new StringBuilder();
            while (!(Peek().Kind == TokenKind.Binary && Peek().Text == ">"))
            {
                if (Peek().Kind == TokenKind.End) throw new StxParseException("Unterminated pragma.");
                var t = Next();
                sb.Append(t.Kind == TokenKind.String ? "'" + t.Text + "'" : t.Text).Append(' ');
            }
            Next();
            return sb.ToString().Trim();
        }

        private List<string> ParseTemporaries()
        {
            var temps = new List<string>();
            if (Peek().Kind != TokenKind.Binary || Peek().Text != "|") return temps;
            Next();
            while (Peek().Kind == TokenKind.Identifier)
                temps.Add(Next().Text);
            if (Peek().Kind != TokenKind.Binary || Peek().Text != "|")
                throw new StxParseException($"Unterminated temporaries at {Peek().Position}.");
            Next();
            return temps;
        }

        private List<StxNode> ParseStatements(TokenKind terminator, List<string>? temps = null)
        {
            var statements = new List<StxNode>();
            while (true)
            {
                while (Peek().Kind == TokenKind.Period) Next();
                if (Peek().Kind == terminator || Peek().Kind == TokenKind.End) break;
                if (temps is not null && Peek().Kind == TokenKind.Binary && Peek().Text == "|")
                {
                    temps.AddRange(ParseTemporaries());
                    continue;
                }
                statements.Add(ParseStatement());
                if (Peek().Kind == TokenKind.Period) continue;
                // TalkDSL samples declare extra temporaries after earlier statements.
                if (temps is not null && Peek().Kind == TokenKind.Binary && Peek().Text == "|")
                    continue;
                break;
            }
            while (Peek().Kind == TokenKind.Period) Next();
            return statements;
        }

        private StxNode ParseStatement()
        {
            if (Peek().Kind == TokenKind.Caret)
            {
                Next();
                return new StxReturn(ParseExpression());
            }
            return ParseExpression();
        }

        private StxNode ParseExpression()
        {
            if (Peek().Kind == TokenKind.Identifier && Peek(1).Kind == TokenKind.Assign)
            {
                var name = Next().Text;
                Next();
                return new StxAssign(name, ParseExpression());
            }

            var primary = ParsePrimary();
            var (expr, lastReceiver, firstMessage) = ParseMessages(primary);
            if (Peek().Kind != TokenKind.Semicolon)
                return expr;
            if (firstMessage is null || lastReceiver is null)
                throw new StxParseException($"Cascade without a message at {Peek().Position}.");

            var messages = new List<StxMessage> { firstMessage };
            while (Peek().Kind == TokenKind.Semicolon)
            {
                Next();
                messages.Add(ParseCascadeMessage());
            }
            return new StxCascade(lastReceiver, messages);
        }

        /// <summary>Parses unary, binary then keyword messages. Returns the expression, the receiver of
        /// the last message and that message (needed to build cascades).</summary>
        private (StxNode Expr, StxNode? LastReceiver, StxMessage? LastMessage) ParseMessages(StxNode receiver)
        {
            StxNode current = receiver;
            StxNode? lastReceiver = null;
            StxMessage? lastMessage = null;

            while (Peek().Kind == TokenKind.Identifier)
            {
                var sel = Next().Text;
                lastReceiver = current;
                lastMessage = new StxMessage(sel, Array.Empty<StxNode>());
                current = new StxSend(current, sel, Array.Empty<StxNode>());
            }
            while (Peek().Kind == TokenKind.Binary)
            {
                var op = Next().Text;
                var arg = ParseUnaryChain(ParsePrimary());
                lastReceiver = current;
                lastMessage = new StxMessage(op, new[] { arg });
                current = new StxSend(current, op, new[] { arg });
            }
            if (Peek().Kind == TokenKind.Keyword)
            {
                var (selector, args) = ParseKeywordParts();
                lastReceiver = current;
                lastMessage = new StxMessage(selector, args);
                current = new StxSend(current, selector, args);
            }
            return (current, lastReceiver, lastMessage);
        }

        private StxNode ParseUnaryChain(StxNode receiver)
        {
            var current = receiver;
            while (Peek().Kind == TokenKind.Identifier)
                current = new StxSend(current, Next().Text, Array.Empty<StxNode>());
            return current;
        }

        private StxNode ParseBinaryChain(StxNode receiver)
        {
            var current = ParseUnaryChain(receiver);
            while (Peek().Kind == TokenKind.Binary)
            {
                var op = Next().Text;
                var arg = ParseUnaryChain(ParsePrimary());
                current = new StxSend(current, op, new[] { arg });
            }
            return current;
        }

        private (string Selector, List<StxNode> Args) ParseKeywordParts()
        {
            var selector = new StringBuilder();
            var args = new List<StxNode>();
            while (Peek().Kind == TokenKind.Keyword)
            {
                selector.Append(Next().Text);
                args.Add(ParseBinaryChain(ParsePrimary()));
            }
            return (selector.ToString(), args);
        }

        private StxMessage ParseCascadeMessage()
        {
            var t = Peek();
            if (t.Kind == TokenKind.Identifier)
            {
                Next();
                return new StxMessage(t.Text, Array.Empty<StxNode>());
            }
            if (t.Kind == TokenKind.Binary)
            {
                Next();
                return new StxMessage(t.Text, new[] { ParseUnaryChain(ParsePrimary()) });
            }
            if (t.Kind == TokenKind.Keyword)
            {
                var (selector, args) = ParseKeywordParts();
                return new StxMessage(selector, args);
            }
            throw new StxParseException($"Expected a cascade message at {t.Position}, got '{t.Text}'.");
        }

        private StxNode ParsePrimary()
        {
            var t = Peek();
            switch (t.Kind)
            {
                case TokenKind.Identifier:
                    Next();
                    return t.Text switch
                    {
                        "true" => new StxLiteral(StxLiteralKind.True, "true"),
                        "false" => new StxLiteral(StxLiteralKind.False, "false"),
                        "nil" => new StxLiteral(StxLiteralKind.Nil, "nil"),
                        _ => new StxVariable(t.Text)
                    };
                case TokenKind.Integer:
                    Next();
                    return new StxLiteral(StxLiteralKind.Integer, t.Text);
                case TokenKind.Float:
                    Next();
                    return new StxLiteral(StxLiteralKind.Float, t.Text);
                case TokenKind.String:
                    Next();
                    return new StxLiteral(StxLiteralKind.String, t.Text);
                case TokenKind.Symbol:
                    Next();
                    return new StxLiteral(StxLiteralKind.Symbol, t.Text);
                case TokenKind.Character:
                    Next();
                    return new StxLiteral(StxLiteralKind.Character, t.Text);
                case TokenKind.LParen:
                {
                    Next();
                    var inner = ParseExpression();
                    Expect(TokenKind.RParen);
                    return inner;
                }
                case TokenKind.LBracket:
                    return ParseBlock();
                case TokenKind.LiteralArrayOpen:
                    Next();
                    return ParseLiteralArrayRest();
                case TokenKind.DictionaryOpen:
                {
                    Next();
                    var items = ParseStatements(TokenKind.RBrace);
                    Expect(TokenKind.RBrace);
                    return new StxDictionary(items);
                }
                case TokenKind.LBrace:
                {
                    Next();
                    var items = ParseStatements(TokenKind.RBrace);
                    Expect(TokenKind.RBrace);
                    return new StxBraceArray(items);
                }
                default:
                    throw new StxParseException($"Unexpected '{t.Text}' at {t.Position}.");
            }
        }

        private StxNode ParseLiteralArrayRest()
        {
            var elements = new List<StxNode>();
            while (Peek().Kind != TokenKind.RParen)
            {
                var t = Next();
                switch (t.Kind)
                {
                    case TokenKind.End:
                        throw new StxParseException("Unterminated literal array.");
                    case TokenKind.LParen:
                    case TokenKind.LiteralArrayOpen:
                        elements.Add(ParseLiteralArrayRest());
                        break;
                    case TokenKind.DictionaryOpen:
                    {
                        var items = ParseStatements(TokenKind.RBrace);
                        Expect(TokenKind.RBrace);
                        elements.Add(new StxDictionary(items));
                        break;
                    }
                    case TokenKind.Integer: elements.Add(new StxLiteral(StxLiteralKind.Integer, t.Text)); break;
                    case TokenKind.Float: elements.Add(new StxLiteral(StxLiteralKind.Float, t.Text)); break;
                    case TokenKind.String: elements.Add(new StxLiteral(StxLiteralKind.String, t.Text)); break;
                    case TokenKind.Symbol: elements.Add(new StxLiteral(StxLiteralKind.Symbol, t.Text)); break;
                    case TokenKind.Character: elements.Add(new StxLiteral(StxLiteralKind.Character, t.Text)); break;
                    case TokenKind.Identifier:
                        elements.Add(t.Text switch
                        {
                            "true" => new StxLiteral(StxLiteralKind.True, "true"),
                            "false" => new StxLiteral(StxLiteralKind.False, "false"),
                            "nil" => new StxLiteral(StxLiteralKind.Nil, "nil"),
                            _ => new StxLiteral(StxLiteralKind.Symbol, t.Text)
                        });
                        break;
                    case TokenKind.Keyword:
                    case TokenKind.Binary:
                        elements.Add(new StxLiteral(StxLiteralKind.Symbol, t.Text));
                        break;
                    default:
                        throw new StxParseException($"Unsupported literal array element '{t.Text}' at {t.Position}.");
                }
            }
            Next();
            return new StxLiteralArray(elements);
        }

        private StxNode ParseBlock()
        {
            Expect(TokenKind.LBracket);
            var parameters = new List<string>();
            while (Peek().Kind == TokenKind.Colon)
            {
                Next();
                parameters.Add(Expect(TokenKind.Identifier).Text);
            }
            if (parameters.Count > 0)
            {
                if (Peek().Kind == TokenKind.Binary && Peek().Text == "|")
                    Next();
                else if (Peek().Kind != TokenKind.RBracket)
                    throw new StxParseException($"Expected '|' after block parameters at {Peek().Position}.");
            }
            var temps = ParseTemporaries();
            var statements = ParseStatements(TokenKind.RBracket, temps);
            Expect(TokenKind.RBracket);
            return new StxBlock(parameters, temps, statements);
        }

        private static (List<Token> Tokens, bool HasComments) Tokenize(string s)
        {
            var tokens = new List<Token>();
            bool hasComments = false;
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '"')
                {
                    hasComments = true;
                    var end = s.IndexOf('"', i + 1);
                    if (end < 0) throw new StxParseException("Unterminated comment.");
                    i = end + 1;
                    continue;
                }
                int start = i;
                if (char.IsLetter(c) || c == '_')
                {
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    if (i < s.Length && s[i] == ':' && (i + 1 >= s.Length || s[i + 1] != '='))
                    {
                        i++;
                        tokens.Add(new Token(TokenKind.Keyword, s[start..i], start));
                    }
                    else
                        tokens.Add(new Token(TokenKind.Identifier, s[start..i], start));
                    continue;
                }
                if (char.IsDigit(c) || (c == '-' && i + 1 < s.Length && char.IsDigit(s[i + 1]) && AllowsNegativeLiteral(tokens)))
                {
                    tokens.Add(ReadNumber(s, ref i));
                    continue;
                }
                switch (c)
                {
                    case '\'':
                        tokens.Add(new Token(TokenKind.String, ReadString(s, ref i), start));
                        continue;
                    case '$':
                        if (i + 1 >= s.Length) throw new StxParseException("Dangling '$'.");
                        tokens.Add(new Token(TokenKind.Character, s[i + 1].ToString(), start));
                        i += 2;
                        continue;
                    case '#':
                        tokens.Add(ReadHash(s, ref i));
                        continue;
                    case ':':
                        if (i + 1 < s.Length && s[i + 1] == '=')
                        {
                            tokens.Add(new Token(TokenKind.Assign, ":=", start));
                            i += 2;
                        }
                        else
                        {
                            tokens.Add(new Token(TokenKind.Colon, ":", start));
                            i++;
                        }
                        continue;
                    case '^': tokens.Add(new Token(TokenKind.Caret, "^", start)); i++; continue;
                    case '.': tokens.Add(new Token(TokenKind.Period, ".", start)); i++; continue;
                    case ';': tokens.Add(new Token(TokenKind.Semicolon, ";", start)); i++; continue;
                    case '(': tokens.Add(new Token(TokenKind.LParen, "(", start)); i++; continue;
                    case ')': tokens.Add(new Token(TokenKind.RParen, ")", start)); i++; continue;
                    case '[': tokens.Add(new Token(TokenKind.LBracket, "[", start)); i++; continue;
                    case ']': tokens.Add(new Token(TokenKind.RBracket, "]", start)); i++; continue;
                    case '{': tokens.Add(new Token(TokenKind.LBrace, "{", start)); i++; continue;
                    case '}': tokens.Add(new Token(TokenKind.RBrace, "}", start)); i++; continue;
                }
                if (IsBinaryChar(c))
                {
                    // A lone '|' is always its own token (temporaries / block parameters).
                    if (c == '|')
                    {
                        tokens.Add(new Token(TokenKind.Binary, "|", start));
                        i++;
                        continue;
                    }
                    while (i < s.Length && IsBinaryChar(s[i]) && s[i] != '|' && !(s[i] == '-' && i > start && i + 1 < s.Length && char.IsDigit(s[i + 1])))
                        i++;
                    tokens.Add(new Token(TokenKind.Binary, s[start..i], start));
                    continue;
                }
                throw new StxParseException($"Unexpected character '{c}' at {i}.");
            }
            tokens.Add(new Token(TokenKind.End, "<end>", s.Length));
            return (tokens, hasComments);
        }

        private static bool AllowsNegativeLiteral(List<Token> tokens)
        {
            if (tokens.Count == 0) return true;
            return tokens[^1].Kind is TokenKind.Binary or TokenKind.Keyword or TokenKind.LParen or TokenKind.LBracket
                or TokenKind.LBrace or TokenKind.Assign or TokenKind.Caret or TokenKind.Period or TokenKind.LiteralArrayOpen
                or TokenKind.DictionaryOpen or TokenKind.Semicolon;
        }

        private static Token ReadNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            bool isFloat = false;
            if (i + 1 < s.Length && s[i] == 'r' && char.IsLetterOrDigit(s[i + 1]))
            {
                i++;
                while (i < s.Length && (char.IsDigit(s[i]) || (s[i] >= 'A' && s[i] <= 'Z'))) i++;
                return new Token(TokenKind.Integer, s[start..i], start);
            }
            if (i + 1 < s.Length && s[i] == '.' && char.IsDigit(s[i + 1]))
            {
                isFloat = true;
                i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'd') &&
                i + 1 < s.Length && (char.IsDigit(s[i + 1]) || (s[i + 1] == '-' && i + 2 < s.Length && char.IsDigit(s[i + 2]))))
            {
                isFloat = true;
                i += 2;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            return new Token(isFloat ? TokenKind.Float : TokenKind.Integer, s[start..i], start);
        }

        private static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (true)
            {
                if (i >= s.Length) throw new StxParseException("Unterminated string.");
                if (s[i] == '\'')
                {
                    if (i + 1 < s.Length && s[i + 1] == '\'')
                    {
                        sb.Append('\'');
                        i += 2;
                        continue;
                    }
                    i++;
                    return sb.ToString();
                }
                sb.Append(s[i++]);
            }
        }

        private static Token ReadHash(string s, ref int i)
        {
            int start = i;
            i++;
            if (i >= s.Length) throw new StxParseException("Dangling '#'.");
            char c = s[i];
            if (c == '(') { i++; return new Token(TokenKind.LiteralArrayOpen, "#(", start); }
            if (c == '{') { i++; return new Token(TokenKind.DictionaryOpen, "#{", start); }
            if (c == '\'') return new Token(TokenKind.Symbol, ReadString(s, ref i), start);
            if (char.IsLetter(c) || c == '_')
            {
                int symStart = i;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == ':')) i++;
                return new Token(TokenKind.Symbol, s[symStart..i], start);
            }
            if (IsBinaryChar(c))
            {
                int symStart = i;
                while (i < s.Length && IsBinaryChar(s[i])) i++;
                return new Token(TokenKind.Symbol, s[symStart..i], start);
            }
            throw new StxParseException($"Unsupported '#' literal at {start}.");
        }
    }
}
