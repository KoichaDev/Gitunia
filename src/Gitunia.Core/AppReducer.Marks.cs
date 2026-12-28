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

            var isUsed = update.Effects.Any(effect => effect is IBulkEffect bulk && bulk.TabId == tab.Id);
            var marks = isUsed ? MarkSet.None : tab.Marks.Retain(SidebarMarks.Existing(tab, tab.Marks.Kind));
            if (!ReferenceEquals(marks, tab.Marks))
            {
                next = WithTab(next, tab with { Marks = marks });
            }
        }

        return next;
    }
}
