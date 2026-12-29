using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Marks;
using Gitunia.Core.Workspaces.Panes;
using Gitunia.Core.Workspaces.Repositories;

namespace Gitunia.Tui.App.WorkingTree;

// Marking files of the lists for stage, unstage and discard.
public sealed partial class WorkingTreeActionHandler
{
    // Tab marks the file (on a folder: everything in it) and steps down, or marks the Visual range and ends it. With
    // nothing to mark it keeps its global meaning, the next pane.
    private bool TryMark(RepositoryState tab, ActionId action)
    {
        if (action != ActionIds.MarkToggle)
        {
            return false;
        }

        var focused = tab.View.FocusedPane;
        var section = WorkingPanes.SectionOf(focused);
        if (!WorkingPanes.IsList(focused)
            || tab.WorkingTree is not { Selection: { } selection } tree
            || selection.Section != section)
        {
            return TryFocus(tab, ActionIds.PaneNext);
        }

        var range = ListRange(tab);
        var first = range?.First ?? selection.Index;
        var last = range?.Last ?? selection.Index;
        var paths = WorkingMarks.Under(tree, section, first, last);
        if (paths.IsEmpty)
        {
            return TryFocus(tab, ActionIds.PaneNext);
        }

        Send(tab, new ToggleMarksCommand(WorkingMarks.KindOf(section), paths));
        if (range is null)
        {
            var next = Math.Min(selection.Index + 1, tree.RowsOf(section).Count - 1);
            Send(tab, new SelectWorkingTreeFileCommand(section, next));
        }
        else
        {
            context.Visual?.End();
        }

        return true;
    }

    // Esc in a list clears the marked files first and leaves the view the next time.
    private bool TryClearMarks(RepositoryState tab, ActionId action)
    {
        if (action != ActionIds.NavigateBack
            || !WorkingPanes.IsList(tab.View.FocusedPane)
            || tab.Marks.IsEmpty
            || WorkingMarks.SectionOf(tab.Marks.Kind) is null)
        {
            return false;
        }

        Send(tab, new ClearMarksCommand());

        return true;
    }
}
