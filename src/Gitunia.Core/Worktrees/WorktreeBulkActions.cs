using System.Collections.Immutable;
using Gitunia.Core.Effects;
using Gitunia.Core.Marks;
using Gitunia.Core.Overlays;
using Gitunia.Core.Prompts;
using Gitunia.Core.Text;
using Gitunia.Git.Worktrees;

namespace Gitunia.Core.Worktrees;

/// <summary>Removing, locking and unlocking several marked worktrees.</summary>
internal static class WorktreeBulkActions
{
    private const string Title = "Remove worktrees";

    public static ImmutableArray<AppEffect> AskRemove(WorktreeContext context)
    {
        if (context.IsBusy)
        {
            return [WorktreeReducer.Warn(WorktreeTexts.BusyNotice)];
        }

        var root = context.Tab.Location.RootPath;
        var (paths, skipped) = Split(context, worktree => KeepReason(worktree, root));
        var count = CountText.Plural(paths.Length, "worktree", "worktrees");
        var prompt = new ConfirmPrompt(
            Title,
            [$"Remove {count}? Their branches are kept; commits of a detached HEAD that no branch reaches are lost."],
            string.Empty,
            Title)
        {
            Names = paths,
        };

        return BulkQuestions.Ask(prompt, skipped, new WorktreesRemoveConfirmed(context.Tab.Id, paths, false));
    }

    public static ImmutableArray<AppEffect> AskForce(WorktreesNeedForce needsForce)
    {
        var prompt = new ConfirmPrompt(
            "Remove worktrees with changes",
            ["These hold changed or untracked files. Remove them anyway?"],
            "The uncommitted changes are deleted with the directories (--force). Git keeps no copy: " +
            "this cannot be undone.",
            "Remove and lose changes")
        {
            Names = needsForce.Paths,
        };
        var accepted = new WorktreesRemoveConfirmed(needsForce.TabId, needsForce.Paths, true);

        return BulkQuestions.Ask(prompt, [], accepted);
    }

    public static ImmutableArray<AppEffect> Remove(WorktreesRemoveConfirmed confirmed, WorktreeContext context)
    {
        if (context.IsBusy)
        {
            return [WorktreeReducer.Warn($"{WorktreeTexts.BusyNotice}; {UiTexts.NothingWas("removed")}")];
        }

        var location = context.Tab.Location;

        return [new RemoveWorktreesEffect(context.Tab.Id, location, confirmed.Paths, confirmed.Force)];
    }

    // The empty path of the answer tells LockAccepted that the reason is for every marked worktree.
    public static ImmutableArray<AppEffect> BeginLock(WorktreeContext context)
    {
        if (context.IsBusy)
        {
            return [WorktreeReducer.Warn(WorktreeTexts.BusyNotice)];
        }

        var (paths, skipped) = Split(context, LockReason);
        if (paths.IsEmpty)
        {
            return [BulkQuestions.Nothing(skipped)];
        }

        var count = CountText.Plural(paths.Length, "worktree", "worktrees");
        var request = new PromptRequest(
            "Lock worktrees",
            $"Reason for locking {count}, optional",
            "lock",
            new WorktreeLockAnswer(context.Tab.Id, string.Empty),
            Owner: context.Tab.Id);

        return [new ShowPromptEffect(request)];
    }

    public static ImmutableArray<AppEffect> Lock(string reason, WorktreeContext context)
    {
        if (context.IsBusy)
        {
            return [WorktreeReducer.Warn($"{WorktreeTexts.BusyNotice}; {UiTexts.NothingWas("changed")}")];
        }

        var (paths, skipped) = Split(context, LockReason);
        if (paths.IsEmpty)
        {
            return [BulkQuestions.Nothing(skipped)];
        }

        return [new LockWorktreesEffect(context.Tab.Id, context.Tab.Location, paths, reason)];
    }

    public static ImmutableArray<AppEffect> Unlock(WorktreeContext context)
    {
        if (context.IsBusy)
        {
            return [WorktreeReducer.Warn(WorktreeTexts.BusyNotice)];
        }

        var (paths, skipped) = Split(context, UnlockReason);
        if (paths.IsEmpty)
        {
            return [BulkQuestions.Nothing(skipped)];
        }

        return [new UnlockWorktreesEffect(context.Tab.Id, context.Tab.Location, paths)];
    }

    // Why a marked worktree is left out of an action, empty when it takes part.
    private static string KeepReason(WorktreeInfo worktree, string tabRoot)
    {
        if (WorktreeTexts.RemoveRefusal(worktree, tabRoot).Length == 0)
        {
            return string.Empty;
        }

        if (worktree.IsMain)
        {
            return "main";
        }

        if (worktree.IsLocked)
        {
            return "locked";
        }

        return worktree.IsPrunable ? "missing on disk" : "open in this tab";
    }

    private static string LockReason(WorktreeInfo worktree)
    {
        if (worktree.IsMain)
        {
            return "main";
        }

        return worktree.IsLocked ? "already locked" : string.Empty;
    }

    private static string UnlockReason(WorktreeInfo worktree) => worktree.IsLocked ? string.Empty : "not locked";

    private static MarkedWorktrees Split(WorktreeContext context, Func<WorktreeInfo, string> reasonOf)
    {
        var marked = context.Tab.Worktrees
            .Where(worktree => context.Tab.Marks.Contains(MarkKind.Worktree, worktree.Path))
            .ToList();

        return new MarkedWorktrees(
            [.. marked.Where(worktree => reasonOf(worktree).Length == 0).Select(worktree => worktree.Path)],
            [.. marked
                .Where(worktree => reasonOf(worktree).Length > 0)
                .Select(worktree => $"{worktree.Path} ({reasonOf(worktree)})")]);
    }
}
