using System.Collections.Immutable;
using Gitunia.Core.Sidebar;
using Gitunia.Core.Workspaces.Repositories;

namespace Gitunia.Core.Marks;

/// <summary>Which sidebar rows can be marked and what they are called in a <see cref="MarkSet"/>.</summary>
public static class SidebarMarks
{
    /// <summary>The kind of the entries of a section.</summary>
    public static MarkKind KindOf(SidebarSection section) => section switch
    {
        SidebarSection.Branches => MarkKind.LocalBranch,
        SidebarSection.Remotes => MarkKind.RemoteBranch,
        SidebarSection.Tags => MarkKind.Tag,
        SidebarSection.Worktrees => MarkKind.Worktree,
        _ => MarkKind.Stash,
    };

    /// <summary>The key of an entry row, null for a section or a folder.</summary>
    public static string? KeyOf(SidebarRow row) => row.Kind switch
    {
        SidebarRowKind.Section or SidebarRowKind.Folder => null,
        SidebarRowKind.Worktree => row.Path,
        SidebarRowKind.Stash => row.CommitHash,
        _ => row.Label,
    };

    /// <summary>
    /// What marking a row marks: the entry itself, every entry inside a folder (those the name filter shows), nothing
    /// for a section header.
    /// </summary>
    public static ImmutableArray<string> Under(RepositoryState tab, SidebarRow row)
    {
        if (row.IsFolder)
        {
            var prefix = $"{SidebarFolders.PathOf(row)}{SidebarFolders.Separator}";

            return [.. SidebarBuilder.EntriesOf(tab, row.Section)
                .Where(entry => entry.Label.StartsWith(prefix, StringComparison.Ordinal))
                .Select(entry => entry.Label)];
        }

        return KeyOf(row) is { } key ? [key] : [];
    }

    /// <summary>Every key of a kind that the tab has now.</summary>
    public static HashSet<string> Existing(RepositoryState tab, MarkKind kind)
    {
        var section = Enum.GetValues<SidebarSection>().First(candidate => KindOf(candidate) == kind);
        var unfiltered = tab with { Sidebar = tab.Sidebar with { Filter = string.Empty } };

        return [.. SidebarBuilder.EntriesOf(unfiltered, section).Select(entry => KeyOf(entry)!)];
    }
}
