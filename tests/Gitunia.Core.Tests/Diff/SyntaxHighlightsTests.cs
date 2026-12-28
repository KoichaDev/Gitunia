using Gitunia.Core.Diff;
using Xunit;

namespace Gitunia.Core.Tests.Diff;

[Trait("Os", "Independent")]
public sealed class SyntaxHighlightsTests
{
    private static readonly SyntaxGrammars Grammars = new();

    [Fact]
    public void GivenACommentOverSeveralLines_WhenAskingALaterLine_ThenItIsAComment()
    {
        var document = Document("a.cs", Context("/* first"), Context("   return 1; */"), Context("return 2;"));

        Assert.All(Coloured(document, 1), span => Assert.Equal(SyntaxKind.Comment, span.Kind));
        Assert.Equal("   return 1; */".Length, Coloured(document, 1).Sum(span => span.Length));
        Assert.Contains(new SyntaxSpan(0, 6, SyntaxKind.Keyword), Coloured(document, 2));
    }

    [Fact]
    public void GivenARemovedLineOpeningAComment_WhenColouringTheAddedLine_ThenTheOldSideDoesNotReachIt()
    {
        var document = Document("a.cs", Removed("/* gone"), Added("return 1;"), Context("return 2;"));

        Assert.Equal(SyntaxKind.Comment, Coloured(document, 0)[0].Kind);
        Assert.Equal(SyntaxKind.Keyword, Coloured(document, 1)[0].Kind);
        Assert.Equal(SyntaxKind.Keyword, Coloured(document, 2)[0].Kind);
    }

    [Fact]
    public void GivenAHunkHeaderAfterAnOpenComment_WhenColouringTheNextHunk_ThenItStartsFresh()
    {
        var header = new DiffRow(DiffRowKind.HunkHeader, "@@ -9 +9 @@", null, null, 0);
        var document = Document("a.cs", Added("/* open"), header, Added("return 1;"));

        Assert.Equal(SyntaxKind.Keyword, Coloured(document, 2)[0].Kind);
    }

    [Theory]
    [InlineData("notes.unknownextension")]
    [InlineData("Makefile")]
    public void GivenAFileOfUnknownType_WhenAsking_ThenNothingIsColoured(string path)
    {
        var document = Document(path, Added("return 1;"));

        Assert.Empty(Coloured(document, 0));
    }

    [Fact]
    public void GivenALineOverTheLimit_WhenAsking_ThenItStaysPlainAndTheNextIsColoured()
    {
        var longLine = $"return \"{new string('x', SyntaxHighlights.MaximumLineLength)}\";";
        var document = Document("a.cs", Added(longLine), Added("return 1;"));

        Assert.Empty(Coloured(document, 0));
        Assert.NotEmpty(Coloured(document, 1));
    }

    [Fact]
    public void GivenAFileReadAsContent_WhenAsking_ThenItsPathChoosesTheLanguage()
    {
        var row = new DiffRow(DiffRowKind.Content, "local x = 1", null, 1, -1);
        var document = new DiffDocument([row], [], [], [], 1, "init.lua");

        Assert.Contains(new SyntaxSpan(0, 5, SyntaxKind.Keyword), Coloured(document, 0));
    }

    [Fact]
    public void GivenAnotherDocument_WhenAsking_ThenItsOwnSpansComeBack()
    {
        var highlights = new SyntaxHighlights(Grammars, Timeout.InfiniteTimeSpan);
        var first = Document("a.cs", Added("return 1;"));
        var second = Document("a.cs", Added("// note"));

        Assert.Equal(SyntaxKind.Keyword, highlights.SpansOf(first, 0)[0].Kind);
        Assert.Equal(SyntaxKind.Comment, highlights.SpansOf(second, 0)[0].Kind);
        Assert.Equal(SyntaxKind.Keyword, highlights.SpansOf(first, 0)[0].Kind);
    }

    [Fact]
    public async Task GivenACallThatDoesNotWait_WhenTheHunkIsDone_ThenCompletedIsRaised()
    {
        var highlights = new SyntaxHighlights(Grammars, TimeSpan.Zero);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        highlights.Completed += () => completed.TrySetResult();
        var document = Document("a.cs", [.. Enumerable.Repeat(Added("return 1;"), 400)]);

        highlights.SpansOf(document, 0);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.NotEmpty(highlights.SpansOf(document, 399));
    }

    [Theory]
    [InlineData("source.cs|keyword.type.int.cs", "int", SyntaxKind.Keyword)]
    [InlineData("source.cs|storage.type.cs", "Widget", SyntaxKind.Type)]
    [InlineData("source.cs|keyword.operator.arrow.cs", "=>", SyntaxKind.Text)]
    [InlineData("source.lua|keyword.operator.lua", "and", SyntaxKind.Keyword)]
    [InlineData("source.cs|string.quoted.double.cs", "text", SyntaxKind.StringLiteral)]
    [InlineData("source.ts|string.template.ts|meta.template.expression.ts|variable.other.ts", "a", SyntaxKind.Text)]
    [InlineData("source.cs|comment.line.cs|punctuation.definition.comment.cs", "//", SyntaxKind.Comment)]
    public void GivenTheScopesOfAToken_WhenNamingItsKind_ThenTheInnermostKnownScopeDecides(
        string scopes,
        string token,
        SyntaxKind expected) =>
        Assert.Equal(expected, SyntaxScopes.KindOf(scopes.Split('|'), token));

    private static IReadOnlyList<SyntaxSpan> Coloured(DiffDocument document, int row) =>
        new SyntaxHighlights(Grammars, Timeout.InfiniteTimeSpan).SpansOf(document, row);

    private static DiffDocument Document(string path, params DiffRow[] rows) => new(rows, [], [0], [[path]], 9);

    private static DiffRow Added(string text) => new(DiffRowKind.Added, text, null, 1, 0);

    private static DiffRow Removed(string text) => new(DiffRowKind.Removed, text, 1, null, 0);

    private static DiffRow Context(string text) => new(DiffRowKind.Context, text, 1, 1, 0);
}
