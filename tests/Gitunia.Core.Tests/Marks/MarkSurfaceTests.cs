using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Overlays;
using Gitunia.Core.Prompts;
using Gitunia.Core.Shell;
using Gitunia.Core.Branches;
using Gitunia.Core.Workspaces.Tabs;
using Xunit;

namespace Gitunia.Core.Tests.Marks;

[Trait("Os", "Independent")]
public class MarkSurfaceTests
{
    [Theory]
    [InlineData(DefaultKeymap.SidebarView, KeyMode.Normal, "mark.toggle")]
    [InlineData(DefaultKeymap.MarkListView, KeyMode.Insert, "mark.toggle")]
    [InlineData(DefaultKeymap.FilterListView, KeyMode.Insert, "filter.next")]
    [InlineData(DefaultKeymap.GraphView, KeyMode.Normal, "mark.toggle")]
    [InlineData(DefaultKeymap.DetailView, KeyMode.Normal, "pane.next")]
    public void GivenAView_WhenLookingUpTab_ThenItMarksOnlyWhereRowsCanBeMarked(
        string view,
        KeyMode mode,
        string expected)
    {
        var tabKey = KeySequenceParser.Parse("Tab");

        var binding = DefaultKeymap.Create().EffectiveBindings(mode, view).Single(item => item.Sequence.Equals(tabKey));

        Assert.Equal(expected, binding.Action.Value);
    }

    [Fact]
    public void GivenTheDeleteList_WhenMarkingTwoRowsAndAccepting_ThenBothAreChosen()
    {
        var request = new PromptRequest(
            "Delete branch",
            "Branch to delete",
            "choose",
            new BranchDeleteAnswer(new TabId(1)),
            Choices: [new("a", "a"), new("b", "b"), new("c", "c")],
            ListOnly: true)
        {
            CanMark = true,
        };
        var state = PromptReducer.Reduce(ShellState.Empty, new PromptRequestedCommand(request)).State;
        state = PromptReducer.Reduce(state, new PromptMarkCommand()).State;
        state = PromptReducer.Reduce(state, new PromptMarkCommand()).State;

        var accepted = PromptReducer.Reduce(state, new PromptAcceptedCommand());

        Assert.Equal(["a", "b"], Assert.IsType<BranchesDeleteChosen>(accepted.Next).Names);
    }

    [Theory]
    [InlineData(40, 30)]
    [InlineData(12, 0)]
    public void GivenMoreNamesThanFit_WhenWritingThemOut_ThenTheRestIsCounted(int height, int expectedShown)
    {
        var prompt = new ConfirmPrompt("Delete tags", ["Delete them?"], string.Empty, "Delete tags")
        {
            Names = [.. Enumerable.Range(1, 30).Select(number => $"v{number}")],
        };

        var written = ConfirmLayout.WithNames(prompt, 80, height);

        Assert.True(ConfirmLayout.Fits(written, 80, height));
        if (expectedShown == 30)
        {
            Assert.Equal(31, written.Lines.Count);
        }
        else
        {
            Assert.EndsWith(" more", written.Lines[^1], StringComparison.Ordinal);
        }
    }
}
