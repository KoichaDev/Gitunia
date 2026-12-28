using System.Collections.Immutable;
using Gitunia.Core.Marks;
using Gitunia.Core.Overlays;
using Gitunia.Core.Text;

namespace Gitunia.Core.Stash;

/// <summary>Dropping several marked stashes.</summary>
internal static class StashBulkDrops
{
    private const string Title = "Drop stashes";

    public static ImmutableArray<AppEffect> Ask(StashContext context)
    {
        var entries = context.Stashes
            .Where(entry => context.Marks.Contains(MarkKind.Stash, entry.CommitHash))
            .ToImmutableArray();
        var count = CountText.Plural(entries.Length, "stash", "stashes");
        var prompt = new ConfirmPrompt(Title, [$"Drop {count}?"], string.Empty, Title)
        {
            Names = [.. entries.Select(entry => $"{entry.Name}: {entry.Message}")],
        };

        return BulkQuestions.Ask(prompt, [], new StashesDropConfirmed(context.TabId, entries));
    }
}
