using System.Collections.Immutable;

namespace Gitunia.Core.Worktrees;

/// <summary>The marked worktrees an action can act on, and those it leaves out.</summary>
/// <param name="Paths">Acted on.</param>
/// <param name="Skipped">Left out.</param>
internal sealed record MarkedWorktrees(ImmutableArray<string> Paths, ImmutableArray<string> Skipped);
