namespace DbSchemaManager.Domain.Compare;

public enum LineChange
{
    Same,

    /// <summary>兩側都有這一行位置，但內容不同。</summary>
    Changed,

    /// <summary>只有基準有這一行。</summary>
    BaseOnly,

    /// <summary>只有目標有這一行。</summary>
    TargetOnly,
}

/// <summary>一行文字中的一段；<see cref="Highlight"/> 為 true 時是與另一側不同的字元。</summary>
public sealed record TextSegment(string Text, bool Highlight);

/// <summary>並排顯示的一列；沒有該側的行時，該側的行號與文字為 null、片段為空。</summary>
public sealed record DiffLine(
    LineChange Change,
    int? BaseNumber,
    int? TargetNumber,
    IReadOnlyList<TextSegment> BaseSegments,
    IReadOnlyList<TextSegment> TargetSegments);

public sealed record LineDiffResult(
    IReadOnlyList<DiffLine> Lines,
    int BaseLineCount,
    int BaseDifferentLines,
    int TargetLineCount,
    int TargetDifferentLines);

public static class LineDiff
{
    private static readonly IReadOnlyList<TextSegment> None = [];

    /// <summary>換行統一為 \n、去掉結尾空白後逐行比對；不同的行成對並排，並標出成對兩行中不同的字元。</summary>
    public static LineDiffResult Compute(string? baseText, string? targetText)
    {
        var a = Split(baseText);
        var b = Split(targetText);
        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var lines = new List<DiffLine>();
        var deleted = new List<int>();
        var inserted = new List<int>();
        int x = 0, y = 0;
        while (x < a.Length || y < b.Length)
        {
            if (x < a.Length && y < b.Length && a[x] == b[y])
            {
                Flush(a, b, deleted, inserted, lines);
                lines.Add(new DiffLine(
                    LineChange.Same, x + 1, y + 1, [new TextSegment(a[x], false)], [new TextSegment(b[y], false)]));
                x++;
                y++;
            }
            else if (y == b.Length || (x < a.Length && lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                deleted.Add(x++);
            }
            else
            {
                inserted.Add(y++);
            }
        }

        Flush(a, b, deleted, inserted, lines);
        return new LineDiffResult(
            lines,
            a.Length,
            lines.Count(l => l.Change is LineChange.Changed or LineChange.BaseOnly),
            b.Length,
            lines.Count(l => l.Change is LineChange.Changed or LineChange.TargetOnly));
    }

    private static void Flush(string[] a, string[] b, List<int> deleted, List<int> inserted, List<DiffLine> lines)
    {
        var paired = Math.Min(deleted.Count, inserted.Count);
        for (var k = 0; k < paired; k++)
        {
            var (left, right) = Highlight(a[deleted[k]], b[inserted[k]]);
            lines.Add(new DiffLine(LineChange.Changed, deleted[k] + 1, inserted[k] + 1, left, right));
        }

        for (var k = paired; k < deleted.Count; k++)
        {
            lines.Add(new DiffLine(LineChange.BaseOnly, deleted[k] + 1, null, [new TextSegment(a[deleted[k]], true)], None));
        }

        for (var k = paired; k < inserted.Count; k++)
        {
            lines.Add(new DiffLine(LineChange.TargetOnly, null, inserted[k] + 1, None, [new TextSegment(b[inserted[k]], true)]));
        }

        deleted.Clear();
        inserted.Clear();
    }

    /// <summary>去掉兩行相同的開頭與結尾，中間剩下的部分標成不同。</summary>
    private static (IReadOnlyList<TextSegment>, IReadOnlyList<TextSegment>) Highlight(string left, string right)
    {
        var prefix = 0;
        while (prefix < left.Length && prefix < right.Length && left[prefix] == right[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < left.Length - prefix && suffix < right.Length - prefix
               && left[^(suffix + 1)] == right[^(suffix + 1)])
        {
            suffix++;
        }

        return (Segments(left, prefix, suffix), Segments(right, prefix, suffix));
    }

    private static List<TextSegment> Segments(string text, int prefix, int suffix)
    {
        var result = new List<TextSegment>();
        if (prefix > 0)
        {
            result.Add(new TextSegment(text[..prefix], false));
        }

        var middle = text[prefix..(text.Length - suffix)];
        if (middle.Length > 0)
        {
            result.Add(new TextSegment(middle, true));
        }

        if (suffix > 0)
        {
            result.Add(new TextSegment(text[^suffix..], false));
        }

        return result;
    }

    private static string[] Split(string? text)
    {
        var normalized = (text ?? "").Replace("\r\n", "\n").TrimEnd();
        return normalized.Length == 0 ? [] : normalized.Split('\n');
    }
}
