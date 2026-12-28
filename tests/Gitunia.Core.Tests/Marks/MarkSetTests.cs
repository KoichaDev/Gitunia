using Gitunia.Core.Marks;
using Xunit;

namespace Gitunia.Core.Tests.Marks;

[Trait("Os", "Independent")]
public class MarkSetTests
{
    [Fact]
    public void GivenNothingMarked_WhenTogglingTwice_ThenTheRowIsMarkedAndThenNot()
    {
        var marked = MarkSet.None.Toggle(MarkKind.Tag, ["v1"]);
        Assert.Equal(["v1"], marked.Of(MarkKind.Tag));

        Assert.True(marked.Toggle(MarkKind.Tag, ["v1"]).IsEmpty);
    }

    [Fact]
    public void GivenOneOfAFolderMarked_WhenTogglingTheFolder_ThenAllAreMarked()
    {
        var marked = MarkSet.None
            .Toggle(MarkKind.LocalBranch, ["a/one"])
            .Toggle(MarkKind.LocalBranch, ["a/one", "a/two"]);

        Assert.Equal(["a/one", "a/two"], marked.Keys);
    }

    [Fact]
    public void GivenMarkedBranches_WhenMarkingATag_ThenOnlyTheTagIsMarked()
    {
        var marked = MarkSet.None.Toggle(MarkKind.LocalBranch, ["a"]).Toggle(MarkKind.Tag, ["v1"]);

        Assert.Empty(marked.Of(MarkKind.LocalBranch));
        Assert.Equal(["v1"], marked.Of(MarkKind.Tag));
    }

    [Fact]
    public void GivenAMarkedRowThatIsGone_WhenRetaining_ThenItDropsOut()
    {
        var marked = MarkSet.None.Toggle(MarkKind.Tag, ["v1", "v2"]);

        Assert.Equal(["v2"], marked.Retain(new HashSet<string> { "v2" }).Keys);
    }
}
