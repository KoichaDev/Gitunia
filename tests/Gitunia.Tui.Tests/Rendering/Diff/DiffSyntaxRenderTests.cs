using Gitunia.Core.Diff;
using Gitunia.Tui.Rendering.Diff;
using Gitunia.Tui.Rendering.Graph;
using Gitunia.Tui.Rendering.Styling;
using Xunit;

namespace Gitunia.Tui.Tests.Rendering.Diff;

[Trait("Os", "Independent")]
public sealed class DiffSyntaxRenderTests
{
    private const int Digits = 3;

    private static readonly GraphGlyphSet Glyphs = GraphGlyphSet.Unicode;
    private static readonly DiffRow Row = new(DiffRowKind.Added, "\treturn 42;", null, 7, 0);
    private static readonly SyntaxSpan[] Spans = [new(1, 6, SyntaxKind.Keyword), new(8, 2, SyntaxKind.Number)];

    [Fact]
    public void GivenCodeWithATab_WhenRendering_ThenTheColoursFollowTheExpandedText()
    {
        var line = DiffRowRenderer.Render(Row, 40, Digits, null, false, Glyphs, syntax: Spans);

        Assert.Equal("return", TextOf(line, SyntaxKind.Keyword));
        Assert.Equal("42", TextOf(line, SyntaxKind.Number));
        Assert.Equal("     ;", TextOf(line, SyntaxKind.Text));
    }

    [Fact]
    public void GivenAnAddedLine_WhenRendering_ThenTheTintRunsFromTheMarkerToTheEnd()
    {
        var line = DiffRowRenderer.Render(Row, 40, Digits, null, false, Glyphs, syntax: Spans);

        var marker = line.Segments.Select(segment => segment.Text).ToList().IndexOf("+");
        Assert.All(line.Segments.Take(marker), segment => Assert.Equal(LineTint.None, segment.Tint));
        Assert.All(line.Segments.Skip(marker), segment => Assert.Equal(LineTint.Added, segment.Tint));
        Assert.Equal(SyntaxKind.None, line.Segments[marker].Syntax);
    }

    [Fact]
    public void GivenScrolledCode_WhenRendering_ThenTheColoursMoveWithTheText()
    {
        var line = DiffRowRenderer.Render(Row, 40, Digits, null, false, Glyphs, scroll: 6, syntax: Spans);

        Assert.Equal("turn", TextOf(line, SyntaxKind.Keyword));
        Assert.Equal("42", TextOf(line, SyntaxKind.Number));
    }

    [Fact]
    public void GivenWrappedCode_WhenRenderingTheSecondLine_ThenItKeepsColourAndTint()
    {
        var width = DiffRowRenderer.PrefixWidth(Row, Digits) + 8;

        var line = DiffRowRenderer.RenderSegment(Row, 1, width, Digits, null, false, Glyphs, syntax: Spans);

        Assert.Equal("rn", TextOf(line, SyntaxKind.Keyword));
        Assert.Equal("42", TextOf(line, SyntaxKind.Number));
        Assert.Equal(LineTint.None, line.Segments[0].Tint);
        Assert.Equal(LineTint.Added, line.Segments[^1].Tint);
    }

    [Fact]
    public void GivenASideBySideChange_WhenRendering_ThenEachSideHasItsTintAndColours()
    {
        DiffRow[] rows =
        [
            new(DiffRowKind.Removed, "return 1;", 1, null, 0),
            new(DiffRowKind.Added, "return 2;", null, 1, 0),
        ];
        var document = new DiffDocument(rows, [], [0], [["a.cs"]], 1);
        var highlights = new SyntaxHighlights(new SyntaxGrammars(), Timeout.InfiniteTimeSpan);

        var line = DiffSplitRenderer.Render(
            document,
            new DiffSplitLine(0, 1, false),
            0,
            100,
            Digits,
            null,
            false,
            false,
            Glyphs,
            syntax: highlights);

        Assert.Equal("returnreturn", TextOf(line, SyntaxKind.Keyword));
        Assert.Equal("12", TextOf(line, SyntaxKind.Number));
        var numbers = line.Segments
            .Where(segment => segment.Syntax == SyntaxKind.Number)
            .Select(segment => segment.Tint);
        Assert.Equal([LineTint.Removed, LineTint.Added], numbers);
    }

    private static string TextOf(StyledLine line, SyntaxKind kind) =>
        string.Concat(line.Segments.Where(segment => segment.Syntax == kind).Select(segment => segment.Text)).TrimEnd();
}
