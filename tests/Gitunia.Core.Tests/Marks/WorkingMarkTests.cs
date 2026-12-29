using Gitunia.Core.Discard;
using Gitunia.Core.Effects;
using Gitunia.Core.Marks;
using Gitunia.Core.Staging;
using Gitunia.Core.Workspaces;
using Gitunia.Core.Workspaces.Panes;
using Gitunia.Core.Workspaces.Repositories;
using Gitunia.Core.Workspaces.Tabs;
using Gitunia.Git.Repositories.Models;
using Gitunia.Git.Status.Models;
using Xunit;
using static Gitunia.Tui.Tests.Rendering.WorkingTree.WorkingTreeEntries;

namespace Gitunia.Core.Tests.Marks;

// Marked files of the Changes lists through the root reducer: what stage, unstage and discard act on.
[Trait("Os", "Independent")]
public class WorkingMarkTests
{
    [Fact]
    public void GivenMarkedFiles_WhenStaging_ThenOnlyThoseAreStagedAndTheMarksClear()
    {
        var (state, tabId) = Opened(Modified("a.txt"), Modified("b.txt"), Modified("c.txt"));
        state = Mark(state, tabId, MarkKind.UnstagedFile, "a.txt", "c.txt");

        var update = AppReducer.Reduce(state, new StagingRequested(tabId, StagingAction.Stage));

        var effect = Assert.IsType<StagePathsEffect>(Assert.Single(update.Effects));
        Assert.Equal(["a.txt", "c.txt"], effect.Plan.Paths);
        Assert.True(Tab(update.State, tabId).Marks.IsEmpty);
    }

    [Fact]
    public void GivenMarkedFiles_WhenStagingAll_ThenEveryFileGoes()
    {
        var (state, tabId) = Opened(Modified("a.txt"), Modified("b.txt"));
        state = Mark(state, tabId, MarkKind.UnstagedFile, "b.txt");

        var update = AppReducer.Reduce(state, new StagingRequested(tabId, StagingAction.StageAll));

        var effect = Assert.IsType<StagePathsEffect>(Assert.Single(update.Effects));
        Assert.Equal(["a.txt", "b.txt"], effect.Plan.Paths);
    }

    [Fact]
    public void GivenMarksOfTheStagedList_WhenStaging_ThenTheCursorRowIsStagedAndTheMarksStay()
    {
        var (state, tabId) = Opened(Modified("a.txt"), StagedModified("b.txt"));
        state = Mark(state, tabId, MarkKind.StagedFile, "b.txt");

        var update = AppReducer.Reduce(state, new StagingRequested(tabId, StagingAction.Stage));

        var effect = Assert.IsType<StagePathsEffect>(Assert.Single(update.Effects));
        Assert.Equal(["a.txt"], effect.Plan.Paths);
        Assert.Equal(["b.txt"], Tab(update.State, tabId).Marks.Keys);
    }

    [Fact]
    public void GivenMarkedStagedFiles_WhenUnstaging_ThenThoseAreUnstaged()
    {
        var (state, tabId) = Opened(StagedModified("a.txt"), StagedModified("b.txt"), StagedModified("c.txt"));
        state = Mark(state, tabId, MarkKind.StagedFile, "b.txt", "c.txt");
        state = Apply(state, tabId, new FocusPaneCommand(PaneKind.WorkingStaged));

        var update = AppReducer.Reduce(state, new StagingRequested(tabId, StagingAction.Unstage));

        var effect = Assert.IsType<StagePathsEffect>(Assert.Single(update.Effects));
        Assert.False(effect.IsStage);
        Assert.Equal(["b.txt", "c.txt"], effect.Plan.Paths);
    }

    [Fact]
    public void GivenMarkedFiles_WhenDiscarding_ThenTheDialogNamesThemAndYesDiscardsThem()
    {
        var (state, tabId) = Opened(Modified("a.txt"), Modified("b.txt"), Untracked("new.txt"));
        state = Mark(state, tabId, MarkKind.UnstagedFile, "b.txt", "new.txt");

        var asked = AppReducer.Reduce(state, new DiscardRequested(tabId));

        var confirm = Assert.IsType<ShowConfirmEffect>(Assert.Single(asked.Effects));
        Assert.Equal("Discard changes to 2 marked files?", confirm.Prompt.Lines[0]);
        Assert.Equal(["b.txt", "new.txt (untracked, deleted from disk)"], confirm.Prompt.Names);
        Assert.Equal(2, Tab(asked.State, tabId).Marks.Count);

        var accepted = AppReducer.Reduce(asked.State, confirm.OnAccepted);

        var effect = Assert.IsType<DiscardFilesEffect>(Assert.Single(accepted.Effects));
        Assert.Equal(["b.txt", "new.txt"], effect.Files.Select(file => file.Path));
        Assert.True(Tab(accepted.State, tabId).Marks.IsEmpty);
    }

    [Fact]
    public void GivenAMarkedFileThatIsNoLongerChanged_WhenTheStatusReloads_ThenItsMarkDropsOut()
    {
        var (state, tabId) = Opened(Modified("a.txt"), Modified("b.txt"));
        state = Mark(state, tabId, MarkKind.UnstagedFile, "a.txt", "b.txt");

        state = Apply(state, tabId, new WorkingTreeLoadedCommand(Snapshot(Modified("b.txt"))));

        Assert.Equal(["b.txt"], Tab(state, tabId).Marks.Keys);
    }

    private static AppState Mark(AppState state, TabId tabId, MarkKind kind, params string[] paths) =>
        Apply(state, tabId, new ToggleMarksCommand(kind, [.. paths]));

    private static AppState Apply(AppState state, TabId tabId, RepositoryCommand command) =>
        AppReducer.Reduce(state, new TabCommand(tabId, command)).State;

    private static RepositoryState Tab(AppState state, TabId tabId) => state.Workspace.FindTab(tabId)!;

    private static (AppState State, TabId TabId) Opened(params StatusEntry[] entries)
    {
        var root = Path.Combine(Path.GetTempPath(), "gitunia-working-mark-tests", "alpha");
        var gitDirectory = Path.Combine(root, ".git");
        var location = new RepositoryLocation(root, gitDirectory, gitDirectory, false, false);
        var state = AppReducer.Reduce(AppState.Empty, new OpenRepositoryCommand(location)).State;
        var tabId = state.Workspace.Tabs[0].Id;
        state = Apply(state, tabId, new WorkingTreeLoadedCommand(Snapshot(entries)));
        state = Apply(state, tabId, new OpenWorkingTreeCommand());
        state = Apply(state, tabId, new FocusPaneCommand(PaneKind.WorkingUnstaged));

        return (state, tabId);
    }
}
