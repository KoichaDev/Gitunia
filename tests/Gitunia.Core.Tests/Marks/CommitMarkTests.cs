using Gitunia.Core.Marks;
using Gitunia.Core.Pick;
using Gitunia.Core.Workspaces;
using Gitunia.Core.Workspaces.Repositories;
using Gitunia.Core.Workspaces.Tabs;
using Gitunia.Git.Pick;
using Gitunia.Git.Repositories.Models;
using Xunit;
using static Gitunia.Core.Tests.Pick.PickTestData;

namespace Gitunia.Core.Tests.Marks;

// Marked commits of the graph through the root reducer: cherry-pick and revert use them up.
[Trait("Os", "Independent")]
public class CommitMarkTests
{
    [Fact]
    public void GivenMarkedCommits_WhenTheyArePicked_ThenTheMarksAreUsedUpOnlyOnceThePickRuns()
    {
        var (state, tabId) = Marked(First, Second);

        var started = AppReducer.Reduce(state, Request(tabId, fromMarks: true));
        var read = Assert.Single(started.Effects.OfType<ReadPickCommitsEffect>());
        var ran = AppReducer.Reduce(
            started.State,
            new PickCommitsRead(tabId, PickKind.CherryPick, [Plain(Second), Plain(First)], read.FromMarks));

        Assert.Equal([First, Second], read.Hashes);
        Assert.Equal(2, Tab(started.State, tabId).Marks.Count);
        Assert.True(Assert.Single(ran.Effects.OfType<RunPickEffect>()).UsesMarks);
        Assert.True(Tab(ran.State, tabId).Marks.IsEmpty);
    }

    [Fact]
    public void GivenAMergeAmongMarkedCommits_WhenTheMainlineIsChosen_ThenTheMarksAreUsedUp()
    {
        var (state, tabId) = Marked(First);
        var started = AppReducer.Reduce(state, Request(tabId, fromMarks: true)).State;
        var asked = AppReducer.Reduce(started, new PickCommitsRead(tabId, PickKind.Revert, [Merge(First)], true)).State;

        var ran = AppReducer.Reduce(asked, new PickMainlineChosen(tabId, 1));

        Assert.Equal(1, Tab(asked, tabId).Marks.Count);
        Assert.True(Tab(ran.State, tabId).Marks.IsEmpty);
    }

    [Fact]
    public void GivenMarkedCommits_WhenAnotherCommitIsPicked_ThenTheMarksStay()
    {
        var (state, tabId) = Marked(First);
        var started = AppReducer.Reduce(state, Request(tabId, fromMarks: false)).State;

        var ran = AppReducer.Reduce(started, new PickCommitsRead(tabId, PickKind.CherryPick, [Plain(Third)]));

        Assert.Equal([First], Tab(ran.State, tabId).Marks.Keys);
    }

    [Fact]
    public void GivenMarkedCommits_WhenAskingForTheStatusText_ThenItCountsCommits()
    {
        var (state, tabId) = Marked(First, Second);

        Assert.Equal("2 commits marked", MarkTexts.Status(Tab(state, tabId).Marks));
    }

    private static PickRequested Request(TabId tabId, bool fromMarks) => new(
        tabId,
        PickKind.CherryPick,
        new PickTarget(null, fromMarks ? [Second, First] : [Third], fromMarks));

    private static RepositoryState Tab(AppState state, TabId tabId) => state.Workspace.FindTab(tabId)!;

    private static (AppState State, TabId TabId) Marked(params string[] hashes)
    {
        var root = Path.Combine(Path.GetTempPath(), "gitunia-commit-mark-tests", "alpha");
        var gitDirectory = Path.Combine(root, ".git");
        var location = new RepositoryLocation(root, gitDirectory, gitDirectory, false, false);
        var state = AppReducer.Reduce(AppState.Empty, new OpenRepositoryCommand(location)).State;
        var tabId = state.Workspace.Tabs[0].Id;
        var toggle = new ToggleMarksCommand(MarkKind.Commit, [.. hashes]);

        return (AppReducer.Reduce(state, new TabCommand(tabId, toggle)).State, tabId);
    }
}
