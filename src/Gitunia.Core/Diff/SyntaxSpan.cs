namespace Gitunia.Core.Diff;

/// <summary>A stretch of a line of code with a colour of its own.</summary>
/// <param name="Start">Index of the first UTF-16 character.</param>
/// <param name="Length">Number of characters.</param>
/// <param name="Kind">What it is.</param>
public readonly record struct SyntaxSpan(int Start, int Length, SyntaxKind Kind)
{
    /// <summary>Index after the last character.</summary>
    public int End => Start + Length;
}
