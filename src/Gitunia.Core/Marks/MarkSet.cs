using System.Collections.Immutable;

namespace Gitunia.Core.Marks;

/// <summary>
/// The rows marked for a bulk action in a tab. They are keyed by what they stand for (ref name, worktree path, stash
/// commit), never by row index, so a refresh or a fold keeps them.
/// </summary>
/// <param name="Kind">The kind of every marked row.</param>
/// <param name="Keys">The marked rows, in the order they were marked; empty when nothing is marked.</param>
public sealed record MarkSet(MarkKind Kind, ImmutableArray<string> Keys)
{
    /// <summary>Nothing is marked.</summary>
    public static MarkSet None { get; } = new(MarkKind.LocalBranch, []);

    /// <summary>How many rows are marked.</summary>
    public int Count => Keys.Length;

    /// <summary>Nothing is marked.</summary>
    public bool IsEmpty => Keys.IsEmpty;

    /// <summary>The marked keys when they are of <paramref name="kind"/>, else none.</summary>
    public ImmutableArray<string> Of(MarkKind kind) => Kind == kind ? Keys : [];

    public bool Contains(MarkKind kind, string key) => Kind == kind && Keys.Contains(key);

    /// <summary>
    /// Unmarks <paramref name="keys"/> when all of them are marked, else marks them all. Keys of another kind replace
    /// what was marked.
    /// </summary>
    public MarkSet Toggle(MarkKind kind, ImmutableArray<string> keys)
    {
        var current = Of(kind);
        if (keys.All(current.Contains))
        {
            return Of(kind, current.RemoveRange(keys, StringComparer.Ordinal));
        }

        return Of(kind, current.AddRange(keys.Where(key => !current.Contains(key))));
    }

    /// <summary>The marks that still exist: the others drop out.</summary>
    public MarkSet Retain(IReadOnlySet<string> existing) =>
        Keys.All(existing.Contains) ? this : Of(Kind, Keys.RemoveAll(key => !existing.Contains(key)));

    private static MarkSet Of(MarkKind kind, ImmutableArray<string> keys) =>
        keys.IsEmpty ? None : new MarkSet(kind, keys);
}
