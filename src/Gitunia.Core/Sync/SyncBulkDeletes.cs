using System.Collections.Immutable;
using Gitunia.Core.Marks;
using Gitunia.Core.Overlays;
using Gitunia.Core.Text;
using Gitunia.Git.Refs.Models;

namespace Gitunia.Core.Sync;

/// <summary>Deleting several marked remote branches.</summary>
internal static class SyncBulkDeletes
{
    private const string Title = "Delete branches on remote";

    public static ImmutableArray<AppEffect> Ask(
        ImmutableArray<string> marked,
        ImmutableArray<string> remotes,
        ImmutableArray<RemoteBranchRef> branches,
        SyncContext context)
    {
        var targets = new List<RemoteBranchRef>();
        var skipped = new List<string>();
        foreach (var rowName in marked.Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = RemoteBranchName.Split(rowName, remotes);
            if (branches.FirstOrDefault(item => item.Name == name) is { } target)
            {
                targets.Add(target);
                continue;
            }

            skipped.Add($"{rowName} (not a branch on a remote)");
        }

        var count = CountText.Plural(targets.Count, "branch", "branches");
        var prompt = new ConfirmPrompt(
            Title,
            [$"Delete {count} on the remote? Local branches are not touched."],
            string.Empty,
            "Delete on remote")
        {
            Names = [.. targets.Select(
                target => $"{target.Name.Remote}/{target.Name.Branch} (at {ShortHash.Of(target.CommitHash)})")],
        };

        return BulkQuestions.Ask(prompt, skipped, new SyncDeleteManyConfirmed(context.TabId, [.. targets]));
    }

    public static ImmutableArray<AppEffect> Confirmed(SyncDeleteManyConfirmed confirmed, SyncContext context)
    {
        if (context.IsBusy)
        {
            return [SyncReducer.Post($"{SyncReducer.BusyNotice}; {UiTexts.NothingWas("deleted")}")];
        }

        return [new DeleteRemoteBranchesEffect(context.TabId, context.Location, confirmed.Branches)];
    }
}
