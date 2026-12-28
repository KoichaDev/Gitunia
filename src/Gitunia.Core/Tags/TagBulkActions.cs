using System.Collections.Immutable;
using Gitunia.Core.Marks;
using Gitunia.Core.Overlays;
using Gitunia.Core.Text;
using Gitunia.Git.Refs.Models;

namespace Gitunia.Core.Tags;

/// <summary>Deleting and pushing several marked tags.</summary>
internal static class TagBulkActions
{
    private const string Title = "Delete tags";

    public static ImmutableArray<AppEffect> AskDelete(TagContext context)
    {
        var tags = Marked(context);
        var count = CountText.Plural(tags.Count, "tag", "tags");
        var prompt = new ConfirmPrompt(
            Title,
            [$"Delete {count} locally? Copies on a remote are not touched."],
            string.Empty,
            Title)
        {
            Names = [.. tags.Select(tag => $"{tag.Name} (at {ShortHash.Of(tag.CommitHash)})")],
        };
        var deletions = tags.Select(tag => new TagDeletion(tag.Name, tag.ObjectHash));

        return BulkQuestions.Ask(prompt, [], new TagsDeleteConfirmed(context.TabId, [.. deletions]));
    }

    public static ImmutableArray<AppEffect> RemoteChosen(TagRemoteChosen chosen, TagContext context)
    {
        ImmutableArray<string> names = [.. Marked(context).Select(tag => tag.Name)];
        if (names.IsEmpty)
        {
            return [BulkQuestions.Nothing([])];
        }

        if (chosen.Push)
        {
            return [new PushTagsEffect(context.TabId, context.Location, chosen.Remote, names)];
        }

        var count = CountText.Plural(names.Length, "tag", "tags");
        var prompt = new ConfirmPrompt(
            "Delete tags on remote",
            [$"Delete {count} on the remote {chosen.Remote}? The local tags stay."],
            string.Empty,
            "Delete on remote")
        {
            Names = names,
        };
        var accepted = new TagsDeleteOnRemoteConfirmed(context.TabId, chosen.Remote, names);

        return BulkQuestions.Ask(prompt, [], accepted);
    }

    private static List<GitRef> Marked(TagContext context) =>
        [.. context.Refs
            .Where(reference => reference.Kind == RefKind.Tag
                && context.Marks.Contains(MarkKind.Tag, reference.Name))
            .OrderBy(reference => reference.Name, StringComparer.OrdinalIgnoreCase)];
}
