namespace Gitunia.Core.Marks;

/// <summary>What kind of rows are marked. Only one kind is marked at a time.</summary>
public enum MarkKind
{
    LocalBranch,
    RemoteBranch,
    Tag,
    Worktree,
    Stash,
    UnstagedFile,
    StagedFile,
    Commit,
}
