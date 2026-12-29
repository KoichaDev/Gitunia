using Gitunia.Core.Text;

namespace Gitunia.Core.Marks;

/// <summary>The wording of the marks.</summary>
public static class MarkTexts
{
    /// <summary>The status bar entry (<c>3 branches marked</c>), empty when nothing is marked.</summary>
    public static string Status(MarkSet marks)
    {
        if (marks.IsEmpty)
        {
            return string.Empty;
        }

        var (one, many) = marks.Kind switch
        {
            MarkKind.LocalBranch => ("branch", "branches"),
            MarkKind.RemoteBranch => ("remote branch", "remote branches"),
            MarkKind.Tag => ("tag", "tags"),
            MarkKind.Worktree => ("worktree", "worktrees"),
            MarkKind.Stash => ("stash", "stashes"),
            MarkKind.Commit => ("commit", "commits"),
            _ => ("file", "files"),
        };

        return $"{CountText.Plural(marks.Count, one, many)} marked";
    }
}
