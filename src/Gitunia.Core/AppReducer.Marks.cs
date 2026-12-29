using Gitunia.Core.Effects;
using Gitunia.Core.Marks;
using Gitunia.Core.Workspaces.Repositories;

namespace Gitunia.Core;

// The marked rows of a tab: used up by a bulk action, dropped when what they stand for is gone.
public static partial class AppReducer
{
    private static AppUpdate ReduceBulk(AppState state, RepositoryState tab, BulkFinished finished)
    {
        List<AppEffect> effects =
        [
            new PostStatusEffect(finished.Text, finished.Severity, finished.Detail),
            new RefreshTabEffect(tab.Id),
        ];
        var next = ApplyRunning(state, tab, finished, [.. effects]);
        if (finished.Then is not { } then)
        {
            return new AppUpdate(next, [.. effects]);
        }

        var asked = Reduce(next, then);

        return new AppUpdate(asked.State, [.. effects, .. asked.Effects]);
    }

    private static AppState SettleMarks(AppState state, AppUpdate update)
    {
        var next = state;
        foreach (var tab in state.Workspace.Tabs)
        {
            if (tab.Marks.IsEmpty)
            {
                continue;
            }

            var isUsed = update.Effects.Any(effect => effect is IBulkEffect bulk
                && bulk.UsesMarks
                && bulk.TabId == tab.Id);
            var marks = isUsed ? MarkSet.None : Surviving(tab);
            if (!ReferenceEquals(marks, tab.Marks))
            {
                next = WithTab(next, tab with { Marks = marks });
            }
        }

        return next;
    }

    // The marks whose rows are still there. Files are kept while the status is not loaded. The graph is not part of
    // the state, so the view unmarks the commits a reload dropped.
    private static MarkSet Surviving(RepositoryState tab)
    {
        if (tab.Marks.Kind == MarkKind.Commit)
        {
            return tab.Marks;
        }

        if (WorkingMarks.SectionOf(tab.Marks.Kind) is not { } section)
        {
            return tab.Marks.Retain(SidebarMarks.Existing(tab, tab.Marks.Kind));
        }

        return tab.WorkingTree is { } tree ? tab.Marks.Retain(WorkingMarks.Existing(tree, section)) : tab.Marks;
    }
}
