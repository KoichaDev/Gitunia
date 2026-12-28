using System.Collections.Immutable;

namespace Gitunia.Core.Prompts;

/// <summary>What the user answered: the typed text and, for a picker, the chosen candidate.</summary>
/// <param name="Text">The text in the field when Enter was pressed (the filter of a picker).</param>
/// <param name="Choice">The <see cref="PromptChoice.Value"/> of the highlighted candidate; null for a text prompt.</param>
public sealed record PromptAnswer(string Text, string? Choice)
{
    /// <summary>The marked candidates of a list that allows marking, empty when none is marked.</summary>
    public ImmutableArray<string> Marked { get; init; } = [];
}
