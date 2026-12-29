using System.Collections.Immutable;
using Gitunia.App;
using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Lists;
using Gitunia.Core.Marks;
using Gitunia.Core.Workspaces;
using Gitunia.Core.Workspaces.Panes;
using Gitunia.Core.Workspaces.Repositories;
using Gitunia.Tui.App.Panes;
using Gitunia.Tui.App.Sidebar;
using Gitunia.Tui.App.Tabs;
using Gitunia.Tui.Input;
using Gitunia.Tui.Views;

namespace Gitunia.Tui.App.Pick;

/// <summary>
/// Marking commits in the graph for cherry-pick and revert: <c>Tab</c> marks the commit and steps down, or marks the
/// Visual range and ends it; <c>Esc</c> clears the marks. With nothing to mark <c>Tab</c> goes to the next pane.
/// </summary>
/// <param name="host">Takes the commands and holds the state.</param>
/// <param name="sessions">The shown tab's graph.</param>
/// <param name="lists">The graph list, which owns the cursor.</param>
/// <param name="visual">The Visual range.</param>
/// <param name="panes">Moves the focus when there is nothing to mark.</param>
public sealed class CommitMarkInput(
    Dispatcher host,
    IActiveSessions sessions,
    IPaneLists lists,
    VisualRangeInput visual,
    SidebarInput panes) : IActionHandler
{
    public bool TryExecute(ActionId action, int? count)
    {
        if (host.Workspace.ActiveTab is not { View.FocusedPane: PaneKind.Graph } tab)
        {
            return false;
        }

        if (action == ActionIds.MarkToggle)
        {
            return Mark(tab) || panes.TryExecute(ActionIds.PaneNext, null);
        }

        var isEscape = action == ActionIds.Cancel || action == ActionIds.NavigateBack;
        if (!isEscape || tab.Marks.Of(MarkKind.Commit).IsEmpty)
        {
            return false;
        }

        Send(tab, new ClearMarksCommand());

        return true;
    }

    private bool Mark(RepositoryState tab)
    {
        var list = lists.ListOf(PaneKind.Graph);
        if (sessions.ActiveSession() is not { } session || list.SelectedItem is not { } item)
        {
            return false;
        }

        var range = visual is { IsActive: true, Range: { } active } ? active : new RowRange(item, item);
        ImmutableArray<string> hashes = [.. PickRange.Hashes(session.Graph, range, session.Source.LeadingRows)];
        if (hashes.IsEmpty)
        {
            return false;
        }

        Send(tab, new ToggleMarksCommand(MarkKind.Commit, hashes));
        if (visual.IsActive)
        {
            visual.End();
        }
        else if (session.Source.CommitIndexOf(item) + 1 < session.Graph.Count)
        {
            list.SelectedItem = item + 1;
            list.EnsureSelectedItemVisible();
        }

        return true;
    }

    private void Send(RepositoryState tab, RepositoryCommand command) => host.Dispatch(new TabCommand(tab.Id, command));
}
