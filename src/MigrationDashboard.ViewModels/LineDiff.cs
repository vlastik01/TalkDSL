using System.Text;

namespace MigrationDashboard.ViewModels;

/// <summary>Small line-based unified diff (LCS) for showing what the migrator changed in a file.</summary>
public static class LineDiff
{
    public static string Unified(string before, string after, string beforeLabel, string afterLabel, int context = 3)
    {
        var a = SplitLines(before);
        var b = SplitLines(after);
        var ops = Diff(a, b);
        if (ops.All(o => o.Kind == ' '))
            return "";

        var sb = new StringBuilder();
        sb.Append("--- ").AppendLine(beforeLabel);
        sb.Append("+++ ").AppendLine(afterLabel);

        var i = 0;
        while (i < ops.Count)
        {
            if (ops[i].Kind == ' ')
            {
                i++;
                continue;
            }

            var start = Math.Max(0, i - context);
            var end = i;
            var lastChange = i;
            while (end < ops.Count && end - lastChange <= context * 2)
            {
                if (ops[end].Kind != ' ')
                    lastChange = end;
                end++;
            }
            end = Math.Min(ops.Count, lastChange + context + 1);

            var aStart = ops[start].A + 1;
            var bStart = ops[start].B + 1;
            var aCount = ops.Skip(start).Take(end - start).Count(o => o.Kind != '+');
            var bCount = ops.Skip(start).Take(end - start).Count(o => o.Kind != '-');
            sb.AppendLine($"@@ -{aStart},{aCount} +{bStart},{bCount} @@");
            for (var k = start; k < end; k++)
                sb.Append(ops[k].Kind).AppendLine(ops[k].Text);
            i = end;
        }

        return sb.ToString();
    }

    private readonly record struct Op(char Kind, string Text, int A, int B);

    private static List<Op> Diff(string[] a, string[] b)
    {
        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var x = a.Length - 1; x >= 0; x--)
        for (var y = b.Length - 1; y >= 0; y--)
            lcs[x, y] = a[x] == b[y] ? lcs[x + 1, y + 1] + 1 : Math.Max(lcs[x + 1, y], lcs[x, y + 1]);

        var ops = new List<Op>();
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j])
            {
                ops.Add(new Op(' ', a[i], i, j));
                i++;
                j++;
            }
            else if (lcs[i + 1, j] >= lcs[i, j + 1])
            {
                ops.Add(new Op('-', a[i], i, j));
                i++;
            }
            else
            {
                ops.Add(new Op('+', b[j], i, j));
                j++;
            }
        }
        for (; i < a.Length; i++)
            ops.Add(new Op('-', a[i], i, j));
        for (; j < b.Length; j++)
            ops.Add(new Op('+', b[j], i, j));
        return ops;
    }

    private static string[] SplitLines(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        return lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }
}
