namespace Gitunia.Core.Tags;

/// <summary>One tag of a delete of several.</summary>
/// <param name="Name">The tag.</param>
/// <param name="ObjectHash">What it pointed at, for the restore command.</param>
public sealed record TagDeletion(string Name, string ObjectHash);
