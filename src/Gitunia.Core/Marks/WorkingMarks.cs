using System.Collections.Immutable;
using Gitunia.Core.Workspaces.Repositories;
using Gitunia.Git.Status.Models;

namespace Gitunia.Core.Marks;

/// <summary>
/// The marked files of the Changes view lists, keyed by path. The same path can be in both lists, so each list has its
/// own <see cref="MarkKind"/>.
/// </summary>
public static class WorkingMarks
{
    /// <summary>The kind of the files of a list.</summary>
    public static MarkKind KindOf(WorkingTreeSection section) =>
        section == WorkingTreeSection.Staged ? MarkKind.StagedFile : MarkKind.UnstagedFile;

    /// <summary>The list the marks of a kind are in, null for a sidebar kind.</summary>
    public static WorkingTreeSection? SectionOf(MarkKind kind) => kind switch
    {
        MarkKind.StagedFile => WorkingTreeSection.Staged,
        MarkKind.UnstagedFile => WorkingTreeSection.Unstaged,
        _ => null,
    };

    /// <summary>
    /// What marking rows <paramref name="first"/> to <paramref name="last"/> of a list marks: the file of a file row,
    /// every file under a folder row.
    /// </summary>
    public static ImmutableArray<string> Under(
        WorkingTreeState tree,
        WorkingTreeSection section,
        int first,
        int last)
    {
        var entries = tree.EntriesOf(section);

        return [.. tree.RowsOf(section).EntriesOfRows(first, last).Select(index => entries[index].Path)];
    }

    /// <summary>The marked files of a list, in list order.</summary>
    public static List<StatusEntry> Marked(
        WorkingTreeState tree,
        WorkingTreeSection section,
        ImmutableArray<string> marked)
    {
        var paths = marked.ToHashSet(StringComparer.Ordinal);

        return [.. tree.EntriesOf(section).Where(entry => paths.Contains(entry.Path))];
    }

    /// <summary>Every path a list has now.</summary>
    public static HashSet<string> Existing(WorkingTreeState tree, WorkingTreeSection section) =>
        tree.EntriesOf(section).Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
}
