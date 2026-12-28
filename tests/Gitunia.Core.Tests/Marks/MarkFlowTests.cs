using System.Collections.Immutable;
using Gitunia.Core.Branches;
using Gitunia.Core.Effects;
using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Marks;
using Gitunia.Core.Sidebar;
using Gitunia.Core.Workspaces;
using Gitunia.Core.Workspaces.Panes;
using Gitunia.Core.Workspaces.Repositories;
using Gitunia.Core.Workspaces.Tabs;
using Gitunia.Git.Repositories.Models;
using Xunit;
using static Gitunia.Core.Tests.Sidebar.SidebarFixtures;

namespace Gitunia.Core.Tests.Marks;

// The whole path through the root reducer: Tab in the sidebar, the delete key, the answer.
[Trait("Os", "Independent")]
public class MarkFlowTests
{
    private static readonly ImmutableArray<PaneKind> SidebarAndGraph = [PaneKind.Sidebar, PaneKind.Graph];

    [Fact]
    public void GivenABranchRow_WhenPressingTab_ThenItIsMarkedAndTheCursorMovesDown()
    {
        var state = Press(Opened(1), ActionIds.MarkToggle);

        var tab = state.Workspace.Tabs[0];
        Assert.Equal(["alpha"], tab.Marks.Of(MarkKind.LocalBranch));
        Assert.Equal(2, tab.Sidebar.Cursor);
        Assert.True(SidebarBuilder.Build(tab)[1].IsMarked);
    }

    [Fact]
    public void GivenASectionRow_WhenPressingTab_ThenFocusGoesToTheNextPane()
    {
        var state = Press(Opened(0), ActionIds.MarkToggle);

        var tab = state.Workspace.Tabs[0];
        Assert.True(tab.Marks.IsEmpty);
        Assert.Equal(PaneKind.Graph, tab.View.FocusedPane);
    }

    [Fact]
    public void GivenAFolderRow_WhenPressingTab_ThenEveryBranchInItIsMarked()
    {
        // Rows: Branches, alpha, beta, feat/ (closed), main.
        var state = Press(Opened(3), ActionIds.MarkToggle);

        Assert.Equal(["feat/one", "feat/two"], state.Workspace.Tabs[0].Marks.Of(MarkKind.LocalBranch));
    }

    [Fact]
    public void GivenMarks_WhenPressingEscape_ThenTheyAreClearedAndTheSidebarKeepsTheFocus()
    {
        var state = Press(Press(Opened(1), ActionIds.MarkToggle), ActionIds.Cancel);

        Assert.True(state.Workspace.Tabs[0].Marks.IsEmpty);
        Assert.Equal(PaneKind.Sidebar, state.Workspace.Tabs[0].View.FocusedPane);
    }

    [Fact]
    public void GivenAMarkedBranchThatDisappears_WhenTheRefsReload_ThenItsMarkDropsOut()
    {
        var state = Press(Press(Opened(1), ActionIds.MarkToggle), ActionIds.MarkToggle);
        var tab = state.Workspace.Tabs[0].Id;

        var reloaded = AppReducer.Reduce(state, new TabCommand(tab, new RefsLoadedCommand([Branch("beta")]))).State;

        Assert.Equal(["beta"], reloaded.Workspace.Tabs[0].Marks.Keys);
    }

    [Fact]
    public void GivenMarkedBranches_WhenDeleting_ThenOneQuestionNamesThemAndYesClearsTheMarks()
    {
        var state = Press(Press(Opened(1), ActionIds.MarkToggle), ActionIds.MarkToggle);
        var tab = state.Workspace.Tabs[0].Id;
        var target = new BranchTarget(SidebarRowKind.LocalBranch, "main", null);

        var asked = AppReducer.Reduce(state, new BranchDeleteRequested(tab, target));

        var confirm = Assert.IsType<ShowConfirmEffect>(Assert.Single(asked.Effects));
        Assert.Equal(["Delete 2 branches?"], confirm.Prompt.Lines);
        Assert.StartsWith("alpha (at ", confirm.Prompt.Names[0], StringComparison.Ordinal);
        Assert.Equal(2, asked.State.Workspace.Tabs[0].Marks.Count);

        var accepted = AppReducer.Reduce(asked.State, confirm.OnAccepted);

        var effect = Assert.IsType<DeleteBranchesEffect>(Assert.Single(accepted.Effects));
        Assert.Equal(["alpha", "beta"], effect.Branches.Select(branch => branch.Name));
        Assert.True(accepted.State.Workspace.Tabs[0].Marks.IsEmpty);
    }

    [Fact]
    public void GivenTheCheckedOutBranchIsMarked_WhenDeleting_ThenItIsSkippedAndNamed()
    {
        // The last row is main, the current branch.
        var state = Press(Press(Opened(4), ActionIds.MarkToggle), ActionIds.ListTop);
        var tab = state.Workspace.Tabs[0].Id;
        var target = new BranchTarget(null, null, null);

        var asked = AppReducer.Reduce(state, new BranchDeleteRequested(tab, target));

        var notice = Assert.IsType<PostStatusEffect>(Assert.Single(asked.Effects));
        Assert.Equal("Skipped: main (checked out)", notice.Text);
    }

    private static AppState Opened(int cursor)
    {
        const string root = "/work/repo";
        var location = new RepositoryLocation(root, $"{root}/.git", $"{root}/.git", false, false);
        var state = AppReducer.Reduce(AppState.Empty, new OpenRepositoryCommand(location)).State;
        var tab = state.Workspace.Tabs[0].Id;
        var refs = new RefsLoadedCommand(
            [
                Branch("alpha"),
                Branch("beta"),
                Branch("feat/one"),
                Branch("feat/two"),
                Branch("main", isCurrent: true),
            ]);

        state = Apply(state, tab, refs);
        state = Apply(state, tab, new FocusPaneCommand(PaneKind.Sidebar));

        return Apply(state, tab, new SetSidebarCursorCommand(cursor));
    }

    private static AppState Apply(AppState state, TabId tab, RepositoryCommand command) =>
        AppReducer.Reduce(state, new TabCommand(tab, command)).State;

    private static AppState Press(AppState state, ActionId action)
    {
        var tab = state.Workspace.Tabs[0].Id;

        return AppReducer.Reduce(state, new SidebarActionPressed(tab, action, null, SidebarAndGraph, 10)).State;
    }
}
