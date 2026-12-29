using Gitunia.Core.Graph;
using Gitunia.Core.Lists;
using Gitunia.Git;

namespace Gitunia.Tui.App.Pick;

/// <summary>Turns a Visual range of graph list rows into the hashes of the commits it covers.</summary>
public static class PickRange
{
    /// <summary>
    /// The commits of the rows, newest first as the graph shows them. The rows above the commits and rows past the loaded
    /// end are left out, so a range that reaches beyond the graph never reads outside it.
    /// </summary>
    public static IReadOnlyList<string> Hashes(CommitGraph graph, RowRange range, int leadingRows)
    {
        var first = Math.Max(0, range.First - leadingRows);
        var last = Math.Min(graph.Count - 1, range.Last - leadingRows);
        if (last < first)
        {
            return [];
        }

        return [.. Enumerable.Range(first, last - first + 1).Select(index => graph[index].Id.ToString())];
    }

    /// <summary>The marked commits the graph still has, newest first as it shows them, whatever order they were marked in.</summary>
    public static IReadOnlyList<string> Ordered(CommitGraph graph, IReadOnlyList<string> hashes) =>
        [.. hashes
            .Where(hash => IndexOf(graph, hash) >= 0)
            .OrderBy(hash => IndexOf(graph, hash))];

    /// <summary>The row of a commit in the graph, -1 when it is not there.</summary>
    public static int IndexOf(CommitGraph graph, string hash) =>
        ObjectId.TryParse(hash, out var id) ? graph.IndexOf(id) : -1;
}
