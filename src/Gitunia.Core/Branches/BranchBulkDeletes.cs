using System.Collections.Immutable;
using Gitunia.Core.Marks;
using Gitunia.Core.Overlays;
using Gitunia.Core.Text;
using Gitunia.Git.Refs.Models;

namespace Gitunia.Core.Branches;

/// <summary>Deleting several local branches: one question, then a second one for those with unmerged commits.</summary>
internal static class BranchBulkDeletes
{
    private const string Title = "Delete branches";

    public static ImmutableArray<AppEffect> Ask(IReadOnlyCollection<string> names, BranchContext context)
    {
        if (context.IsBusy)
        {
            return [BranchReducer.Post(BranchRefusals.BusyNotice)];
        }

        var branches = new List<BranchDeletion>();
        var skipped = new List<string>();
        var chosen = context.Refs.Where(
            reference => reference.Kind == RefKind.LocalBranch && names.Contains(reference.Name));
        foreach (var branch in chosen.OrderBy(reference => reference.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (branch.IsCurrent || branch.CheckedOutIn is not null)
            {
                skipped.Add($"{branch.Name} (checked out)");
                continue;
            }

            branches.Add(new BranchDeletion(branch.Name, branch.CommitHash, branch.UpstreamFullName));
        }

        var count = CountText.Plural(branches.Count, "branch", "branches");
        var prompt = new ConfirmPrompt(Title, [$"Delete {count}?"], string.Empty, Title)
        {
            Names = [.. branches.Select(branch => $"{branch.Name} (at {ShortHash.Of(branch.CommitHash)})")],
        };

        return BulkQuestions.Ask(prompt, skipped, new BranchesDeleteConfirmed(context.TabId, [.. branches], false));
    }

    public static ImmutableArray<AppEffect> AskForce(BranchesNeedForce needsForce)
    {
        var branches = needsForce.Branches;
        var prompt = new ConfirmPrompt(
            "Delete unmerged branches",
            ["These have commits that are not on HEAD or their upstream. Deleting them makes those unreachable."],
            string.Empty,
            "Delete anyway")
        {
            Names = [.. branches.Select(branch => branch.Name)],
        };

        return BulkQuestions.Ask(prompt, [], new BranchesDeleteConfirmed(needsForce.TabId, branches, true));
    }

    public static ImmutableArray<AppEffect> Confirmed(BranchesDeleteConfirmed confirmed, BranchContext context)
    {
        if (context.IsBusy)
        {
            return [BranchReducer.Post($"{BranchRefusals.BusyNotice}; {UiTexts.NothingWas("deleted")}")];
        }

        var effect = new DeleteBranchesEffect(
            context.TabId,
            context.Location,
            confirmed.Branches,
            confirmed.Force,
            BranchResolver.HeadCommit(context.Refs));

        return [effect];
    }
}
