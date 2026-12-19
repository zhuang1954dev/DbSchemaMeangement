using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Domain.Tests;

public class LineDiffTests
{
    private static string Text(IReadOnlyList<TextSegment> segments) => string.Concat(segments.Select(s => s.Text));

    [Fact]
    public void Identical_text_has_no_different_lines()
    {
        var result = LineDiff.Compute("a\nb\nc", "a\r\nb\r\nc\r\n");

        Assert.All(result.Lines, l => Assert.Equal(LineChange.Same, l.Change));
        Assert.Equal((3, 0, 3, 0), (result.BaseLineCount, result.BaseDifferentLines, result.TargetLineCount, result.TargetDifferentLines));
    }

    [Fact]
    public void Changed_line_is_paired_and_highlights_only_differing_characters()
    {
        var result = LineDiff.Compute("SELECT a, b\nFROM t", "SELECT a, c\nFROM t");

        var changed = Assert.Single(result.Lines, l => l.Change == LineChange.Changed);
        Assert.Equal((1, 1), (changed.BaseNumber, changed.TargetNumber));
        Assert.Equal([new TextSegment("SELECT a, ", false), new TextSegment("b", true)], changed.BaseSegments);
        Assert.Equal([new TextSegment("SELECT a, ", false), new TextSegment("c", true)], changed.TargetSegments);
        Assert.Equal((2, 1, 2, 1), (result.BaseLineCount, result.BaseDifferentLines, result.TargetLineCount, result.TargetDifferentLines));
    }

    [Fact]
    public void Common_suffix_is_not_highlighted()
    {
        var result = LineDiff.Compute("x = 1;", "x = 22;");

        var changed = result.Lines[0];
        Assert.Equal([new TextSegment("x = ", false), new TextSegment("1", true), new TextSegment(";", false)], changed.BaseSegments);
        Assert.Equal([new TextSegment("x = ", false), new TextSegment("22", true), new TextSegment(";", false)], changed.TargetSegments);
    }

    [Fact]
    public void Line_only_in_base_has_no_target_side()
    {
        var result = LineDiff.Compute("a\nextra\nb", "a\nb");

        var line = Assert.Single(result.Lines, l => l.Change == LineChange.BaseOnly);
        Assert.Equal(2, line.BaseNumber);
        Assert.Null(line.TargetNumber);
        Assert.Equal("extra", Text(line.BaseSegments));
        Assert.Empty(line.TargetSegments);
        Assert.Equal((3, 1, 2, 0), (result.BaseLineCount, result.BaseDifferentLines, result.TargetLineCount, result.TargetDifferentLines));
    }

    [Fact]
    public void Line_only_in_target_has_no_base_side()
    {
        var result = LineDiff.Compute("a\nb", "a\nnew\nb");

        var line = Assert.Single(result.Lines, l => l.Change == LineChange.TargetOnly);
        Assert.Null(line.BaseNumber);
        Assert.Equal(2, line.TargetNumber);
        Assert.Equal("new", Text(line.TargetSegments));
    }

    [Fact]
    public void Unequal_blocks_pair_lines_in_order_then_leave_the_rest_one_sided()
    {
        var result = LineDiff.Compute("keep\nold1\nold2\nold3\nend", "keep\nnew1\nend");

        Assert.Equal(
            [LineChange.Same, LineChange.Changed, LineChange.BaseOnly, LineChange.BaseOnly, LineChange.Same],
            result.Lines.Select(l => l.Change));
        Assert.Equal(["keep", "old1", "old2", "old3", "end"], result.Lines.Select(l => Text(l.BaseSegments)));
    }

    [Fact]
    public void Missing_text_counts_as_zero_lines()
    {
        var result = LineDiff.Compute(null, "a\nb");

        Assert.Equal((0, 0, 2, 2), (result.BaseLineCount, result.BaseDifferentLines, result.TargetLineCount, result.TargetDifferentLines));
        Assert.All(result.Lines, l => Assert.Equal(LineChange.TargetOnly, l.Change));
    }

    [Fact]
    public void Line_numbers_are_one_based_on_each_side()
    {
        var result = LineDiff.Compute("a\nb\nc", "x\na\nc");

        Assert.Equal(
            [(null, 1), (1, 2), (2, null), (3, 3)],
            result.Lines.Select(l => (l.BaseNumber, l.TargetNumber)));
    }
}
