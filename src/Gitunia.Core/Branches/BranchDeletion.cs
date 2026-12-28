namespace Gitunia.Core.Branches;

/// <summary>One branch of a delete of several, as the user saw it when asked.</summary>
/// <param name="Name">The branch.</param>
/// <param name="CommitHash">Its tip, for the restore command.</param>
/// <param name="UpstreamFullName">Its upstream, for the merged check.</param>
public sealed record BranchDeletion(string Name, string CommitHash, string? UpstreamFullName);
