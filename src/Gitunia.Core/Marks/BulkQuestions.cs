using System.Collections.Immutable;
using Gitunia.Core.Effects;
using Gitunia.Core.Overlays;
using Gitunia.Core.Status;
using Gitunia.Core.Text;

namespace Gitunia.Core.Marks;

/// <summary>The one confirm of an action on several marked rows: it names them and those it leaves out.</summary>
public static class BulkQuestions
{
    /// <summary>
    /// Asks before the action, or says why nothing is left to act on when every marked row is skipped.
    /// </summary>
    /// <param name="prompt">The dialog without the skipped rows; its names are the rows acted on.</param>
    /// <param name="skipped">The rows left out, each with its reason.</param>
    /// <param name="accepted">What <c>y</c> starts.</param>
    public static ImmutableArray<AppEffect> Ask(
        ConfirmPrompt prompt,
        IReadOnlyList<string> skipped,
        AppCommand accepted)
    {
        if (prompt.Names.Count == 0)
        {
            return [Nothing(skipped)];
        }

        if (skipped.Count > 0)
        {
            prompt = prompt with { Lines = [SkippedText(skipped), .. prompt.Lines] };
        }

        var unavailable = $"The screen is too small to ask: {UiTexts.NothingWas("changed")}";

        return [new ShowConfirmEffect(prompt, accepted, unavailable)];
    }

    /// <summary>The warning for an action whose marked rows are all left out.</summary>
    public static PostStatusEffect Nothing(IReadOnlyList<string> skipped)
    {
        var text = skipped.Count == 0 ? "The marked rows are gone" : SkippedText(skipped);

        return new PostStatusEffect(text, StatusSeverity.Warning);
    }

    /// <summary>Names the rows left out.</summary>
    public static string SkippedText(IReadOnlyList<string> skipped) => $"Skipped: {string.Join(", ", skipped)}";
}
