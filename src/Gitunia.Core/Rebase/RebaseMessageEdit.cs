using Gitunia.Core.Editing;

namespace Gitunia.Core.Rebase;

/// <summary>The open message editor of a reword: whose message it edits and the editor holding the text.</summary>
/// <param name="Hash">The full hash of the commit being reworded.</param>
/// <param name="Editor">The multi-line editor with the message so far; never changed once it is in a state.</param>
/// <param name="Seed">The message the editor opened with, to tell a typed draft from an untouched one.</param>
/// <param name="Other">The box without the focus when the summary and the description are apart; null for one box.</param>
/// <param name="IsSummary">True while the focused editor is the summary box.</param>
public sealed record RebaseMessageEdit(
    string Hash,
    MessageEditor Editor,
    string Seed = "",
    int Top = 0,
    MessageEditor? Other = null,
    bool IsSummary = false)
{
    // The reword box is a few lines in a popup; PageUp and PageDown jump about that far.
    private const int PageRows = 10;

    private const char LineBreak = '\n';

    /// <summary>True when the summary and the description have a box each.</summary>
    public bool IsSplit => Other is not null;

    /// <summary>The message as git gets it: the one box, or the summary, a blank line and the description.</summary>
    public string Message
    {
        get
        {
            if (Other is null)
            {
                return Editor.Text;
            }

            var summary = IsSummary ? Editor.Text : Other.Text;
            var description = IsSummary ? Other.Text : Editor.Text;

            return Join(summary, description);
        }
    }

    /// <summary>True when there is nothing git would take as a subject.</summary>
    public bool IsBlank => Other is null || IsSummary ? Editor.IsBlank : Other.IsBlank;

    /// <summary>True when the text differs from what the editor opened with.</summary>
    public bool IsChanged => Message != Seed;

    /// <summary>A summary box holding the first line and a description box holding the rest, the summary focused.</summary>
    /// <param name="hash">The commit.</param>
    /// <param name="message">Its full message.</param>
    public static RebaseMessageEdit Split(string hash, string message)
    {
        var end = message.IndexOf(LineBreak, StringComparison.Ordinal);
        var summary = end < 0 ? message : message[..end];
        var description = end < 0 ? string.Empty : message[end..].Trim(LineBreak);

        return new RebaseMessageEdit(
            hash,
            EditorOf(summary),
            Join(summary, description),
            Other: EditorOf(description),
            IsSummary: true);
    }

    /// <summary>Moves the focus to the other box; the same edit when there is only one.</summary>
    public RebaseMessageEdit Switch() =>
        Other is null ? this : this with { Editor = Other, Other = Editor, IsSummary = !IsSummary, Top = 0 };

    /// <summary>A key, command, paste or click of the shared text editor.</summary>
    /// <param name="input">What happened.</param>
    /// <param name="effects">What the change asks of the outside.</param>
    public RebaseMessageEdit Apply(TextEditorEvent input, out AppEffect[] effects)
    {
        var copy = Editor.Clone();
        effects = [.. TextEditing.Apply(copy, input, isTyping: true, PageRows).Effects];

        return this with { Editor = copy };
    }

    private static string Join(string summary, string description) =>
        string.IsNullOrWhiteSpace(description)
            ? summary.TrimEnd()
            : $"{summary.TrimEnd()}{LineBreak}{LineBreak}{description.TrimEnd()}";

    private static MessageEditor EditorOf(string text)
    {
        var editor = new MessageEditor();
        editor.SetText(text);
        editor.MarkUndoPoint();

        return editor;
    }
}
