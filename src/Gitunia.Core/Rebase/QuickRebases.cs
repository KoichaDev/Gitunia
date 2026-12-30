using System.Collections.Immutable;
using Gitunia.Core.Effects;
using Gitunia.Core.Text;
using Gitunia.Git.Rebase;

namespace Gitunia.Core.Rebase;

/// <summary>
/// Fixup, reword and drop of the commit selected in the graph (ux-workflows.md, workflow 3, "Quick rebase"), run
/// through the interactive rebase engine with a todo built by the writer. Each goes through a confirm that names the
/// commit, how many later commits get new hashes, the force-push warning and the undo; a planned reword goes to the
/// message editor of <see cref="RebaseEditorReducer"/> instead. The refusals are the rebase's and none of them runs git. What the action acts on is fixed when
/// it is asked, and the question is dropped when the tab, an overlay or HEAD changed meanwhile.
/// </summary>
internal static class QuickRebases
{
    private const string SelectNotice = "Select a commit in the graph first";

    public static ImmutableArray<AppEffect> Request(QuickRebaseRequested request, RebaseContext context)
    {
        if (request.CommitHash is not { } hash)
        {
            return [RebaseReducer.Post(SelectNotice)];
        }

        if (context.IsBusy)
        {
            return [RebaseReducer.Post(RebaseReducer.BusyNotice)];
        }

        var tab = context.Tab;
        var messagesOnly = request.Kind == QuickRebaseKind.Reword;
        if (RebaseGuard.Refusal(tab, null, messagesOnly) is { } refusal)
        {
            return [RebaseReducer.Post(refusal)];
        }

        return [new PlanQuickRebaseEffect(tab.Id, tab.Location, request.Kind, hash)];
    }

    // The plan is a few git calls, so the question opens when it is answered; the state is checked again then. The
    // plan's own running mark is still set here, so the busy flag is not asked.
    public static ImmutableArray<AppEffect> Planned(QuickRebasePlan plan, RebaseContext context)
    {
        if (!StillValid(plan, context))
        {
            return [RebaseReducer.Post(RebaseReducer.ChangedNotice)];
        }

        return Ask(plan, context);
    }

    // The dialog can outlive the state it was opened in.
    public static ImmutableArray<AppEffect> Confirmed(QuickRebaseTarget target, RebaseContext context)
    {
        var tab = context.Tab;
        if (context.IsBusy)
        {
            return [RebaseReducer.Post($"{RebaseReducer.BusyNotice}; {UiTexts.NothingWas("rebased")}")];
        }

        if (RebaseGuard.Refusal(tab, null) is { } refusal)
        {
            return [RebaseReducer.Post(refusal)];
        }

        if (!string.Equals(tab.Head?.CommitHash, target.Plan.Head, StringComparison.Ordinal))
        {
            return [RebaseReducer.Post(RebaseReducer.ChangedNotice)];
        }

        return [new RunQuickRebaseEffect(tab.Id, tab.Location, target)];
    }

    private static ImmutableArray<AppEffect> Ask(QuickRebasePlan plan, RebaseContext context)
    {
        var tab = context.Tab;
        var target = new QuickRebaseTarget(tab.Id, plan, tab.Head!.BranchName!, null);
        var current = RebaseReducer.CurrentBranch(tab.Refs);
        var confirm = QuickRebaseTexts.Confirm(target, current, RebaseGuard.AutoStashNote(tab));
        var accepted = new QuickRebaseConfirmed(tab.Id, target);

        return [new ShowConfirmEffect(confirm, accepted, RebaseReducer.TooSmallNotice)];
    }

    private static bool StillValid(QuickRebasePlan plan, RebaseContext context)
    {
        var tab = context.Tab;

        return RebaseGuard.Refusal(tab, null) is null
            && string.Equals(tab.Head?.CommitHash, plan.Head, StringComparison.Ordinal)
            && !context.IsOverlayOpen;
    }
}
