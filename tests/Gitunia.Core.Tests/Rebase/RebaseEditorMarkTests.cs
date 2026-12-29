using Gitunia.Core.Effects;
using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Rebase;
using Gitunia.Git.Rebase;
using Xunit;
using static Gitunia.Core.Tests.Rebase.RebaseTestData;

namespace Gitunia.Core.Tests.Rebase;

[Trait("Os", "Independent")]
public class RebaseEditorMarkTests
{
    [Fact]
    public void GivenARow_WhenTogglingTwice_ThenItIsMarkedAndUnmarkedAndTheHighlightMovesDown()
    {
        var marked = State(3).ToggleMark();

        Assert.Equal(["c0"], marked.Marked);
        Assert.Equal(1, marked.SelectedIndex);
        Assert.False(marked.IsModified);
        Assert.Empty(marked.MoveTo(0).ToggleMark().Marked);
    }

    [Theory]
    [InlineData(RebaseTodoAction.Squash)]
    [InlineData(RebaseTodoAction.Fixup)]
    [InlineData(RebaseTodoAction.Drop)]
    public void GivenMarkedCommits_WhenSettingAnAction_ThenOnlyTheyChangeAndTheMarksClear(RebaseTodoAction action)
    {
        var state = Marked(State(5), 1, 3).SetAction(action);

        Assert.Equal(
            [RebaseTodoAction.Pick, action, RebaseTodoAction.Pick, action, RebaseTodoAction.Pick],
            state.Rows.Select(row => row.Action));
        Assert.Empty(state.Marked);
    }

    [Theory]
    [InlineData(-1, "c1,c0,c3,c2,c4", "1,3")]
    [InlineData(-9, "c1,c0,c3,c2,c4", "1,3")]
    [InlineData(1, "c0,c2,c1,c4,c3", "1,3")]
    public void GivenTwoMarksWithAGap_WhenMoving_ThenTheGapStaysAndTheyStopAtTheEnd(
        int delta,
        string expected,
        string marks)
    {
        var start = Marked(State(5), [.. marks.Split(',').Select(int.Parse)]);

        var state = start.MoveRow(delta);

        Assert.Equal(expected.Split(','), state.Rows.Select(row => row.Hash));
        Assert.Equal(["c1", "c3"], state.Marked.Order());
        Assert.Equal(start.Selected!.Hash, state.Selected!.Hash);
    }

    [Fact]
    public void GivenAdjacentMarks_WhenMovingSeveralSteps_ThenTheyStayTogetherInOrder()
    {
        var state = Marked(State(5), 0, 1).MoveRow(2);

        Assert.Equal(["c2", "c3", "c0", "c1", "c4"], state.Rows.Select(row => row.Hash));
    }

    [Fact]
    public void GivenMarks_WhenPressingEscape_ThenTheMarksClearAndTheEditorStaysOpen()
    {
        var session = Session(Marked(State(3), 0).SetAction(RebaseTodoAction.Pick));
        session = Press(session, ActionIds.MarkToggle).Session;

        var update = Press(session, ActionIds.NavigateBack);

        Assert.Empty(update.Session.Editor!.Marked);
        Assert.False(update.Session.Editor.IsDiscardPending);
    }

    [Fact]
    public void GivenMarks_WhenRewording_ThenEachMarkedCommitIsEditedInReplayOrder()
    {
        var start = Marked(Messaged(State(4)), 3, 1);
        var session = Session(start);

        var first = Press(session, ActionIds.RebaseEditorReword);
        Assert.Equal("c1", first.Session.Editor!.Edit!.Hash);

        var second = Press(first.Session, ActionIds.RebaseEditorMessageSave);
        Assert.Equal("c3", second.Session.Editor!.Edit!.Hash);
        Assert.Equal(
            [KeyMode.Normal, KeyMode.Insert],
            second.Effects.OfType<SetKeyModeEffect>().Select(effect => effect.Mode));

        var done = Press(second.Session, ActionIds.RebaseEditorMessageSave);
        Assert.Null(done.Session.Editor!.Edit);
        Assert.Empty(done.Session.Editor.Marked);
        Assert.Equal(KeyMode.Normal, Assert.Single(done.Effects.OfType<SetKeyModeEffect>()).Mode);
        Assert.Equal(2, done.Session.Editor.Rows.Count(row => row.Action == RebaseTodoAction.Reword));
    }

    [Fact]
    public void GivenAMarkedReword_WhenPressingEscape_ThenItStopsAndTheRestStaysMarked()
    {
        var session = Session(Marked(Messaged(State(3)), 0, 1));
        var first = Press(session, ActionIds.RebaseEditorReword);

        var stopped = Press(first.Session, ActionIds.Cancel);

        Assert.Null(stopped.Session.Editor!.Edit);
        Assert.False(stopped.Session.Editor.IsRewordingMarked);
        Assert.Equal(["c0", "c1"], stopped.Session.Editor.Marked.Order());
    }

    private static RebaseEditorState State(int count) => RebaseEditorState.Create(
        Tab,
        "main",
        "topic",
        RebaseBase.OntoCommit(Target),
        Tip,
        [.. Enumerable.Range(0, count).Select(number => new RebaseTodoCommit($"c{number}", $"subject {number}"))]);

    // A message on every row, so a reword opens at once and reads nothing from git.
    private static RebaseEditorState Messaged(RebaseEditorState state) =>
        state with { Rows = [.. state.Rows.Select(row => row with { Message = row.Subject })] };

    private static RebaseEditorState Marked(RebaseEditorState state, params int[] indexes)
    {
        foreach (var index in indexes)
        {
            state = state.MoveTo(index).ToggleMark();
        }

        return state;
    }

    private static RebaseEditorSession Session(RebaseEditorState editor) => new(editor, 0, false);

    private static RebaseEditorUpdate Press(RebaseEditorSession session, ActionId action) =>
        RebaseEditorReducer.Reduce(
            session,
            new RebaseEditorActionPressed(Tab, action, null, 10),
            new RebaseEditorContext(Repository(), true, false, false));
}
