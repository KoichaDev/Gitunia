using System.Collections.Immutable;
using Gitunia.Core.Editing;
using Gitunia.Core.Lists;
using Gitunia.Core.Text;
using Gitunia.Core.Workspaces.Tabs;
using Gitunia.Git.Rebase;

namespace Gitunia.Core.Rebase;

/// <summary>
/// The open todo editor of an interactive rebase (ux-workflows.md, workflow 3, "Interactive rebase"): the commits of the range in
/// replay order (the first row is replayed first, as in git's own todo), the action of each, the highlighted row and
/// the message editor of a reword. Pure: it never starts git; <see cref="ToEntries"/> is what the engine takes.
/// </summary>
/// <param name="TabId">The tab the editor was opened in; the rebase runs there.</param>
/// <param name="BranchName">The branch being rebased.</param>
/// <param name="TargetLabel">The commit, branch or tag the commits are replayed onto, as the user chose it.</param>
/// <param name="Base">Where the range starts.</param>
/// <param name="OldTip">HEAD when the editor opened: the undo hint, and the check that nothing moved.</param>
/// <param name="Rows">The todo as edited.</param>
/// <param name="Original">The todo as read, to tell whether anything changed.</param>
/// <param name="SelectedIndex">Index into <paramref name="Rows"/>.</param>
/// <param name="Edit">The open message editor, null when the list is shown.</param>
/// <param name="Drafts">Messages typed into a reword and left with Esc, by commit hash; they come back when the commit is edited again.</param>
/// <param name="IsDiscardPending">The first <c>Esc</c> on an edited todo was pressed; the next one closes it.</param>
public sealed record RebaseEditorState(
    TabId TabId,
    string BranchName,
    string TargetLabel,
    RebaseBase Base,
    string OldTip,
    IReadOnlyList<RebaseEditorRow> Rows,
    IReadOnlyList<RebaseEditorRow> Original,
    int SelectedIndex = 0,
    RebaseMessageEdit? Edit = null,
    bool IsDiscardPending = false,
    IReadOnlyDictionary<string, string>? Drafts = null)
{
    /// <summary>
    /// The hashes of the commits marked with <c>Tab</c>. They are the editor's own, not the tab's marks: the rows live
    /// only as long as the editor does.
    /// </summary>
    public ImmutableHashSet<string> Marked { get; init; } = [];

    /// <summary>True while the marked commits are reworded one after the other.</summary>
    public bool IsRewordingMarked { get; init; }

    /// <summary>
    /// True while the message editor opened straight from the graph: saving asks to rebase at once, and leaving it
    /// closes the todo behind it.
    /// </summary>
    public bool IsDirectReword { get; init; }

    /// <summary>The state for a freshly read range: every commit is a pick.</summary>
    public static RebaseEditorState Create(
        TabId tabId,
        string branchName,
        string targetLabel,
        RebaseBase rebaseBase,
        string oldTip,
        IReadOnlyList<RebaseTodoCommit> commits)
    {
        var rows = commits
            .Select(commit => new RebaseEditorRow(
                commit.Hash,
                commit.Subject,
                commit.Action,
                Argument: commit.Argument))
            .ToList();
        return new RebaseEditorState(tabId, branchName, targetLabel, rebaseBase, oldTip, rows, rows);
    }

    /// <summary>The highlighted row, null for an empty todo.</summary>
    public RebaseEditorRow? Selected =>
        Rows.Count == 0 ? null : Rows[ListViewport.ClampIndex(SelectedIndex, Rows.Count)];

    /// <summary>True when the order, an action or a message differs from the todo as read.</summary>
    public bool IsModified => !Rows.Select(Effective).SequenceEqual(Original.Select(Effective));

    /// <summary>True when a typed message was left with Esc and would be lost by closing the todo.</summary>
    public bool HasDrafts => Drafts is { Count: > 0 };

    /// <summary>True when the message editor is open.</summary>
    public bool IsEditingMessage => Edit is not null;

    /// <summary>Commits the rebase keeps (everything but drops).</summary>
    public int KeptCount => Rows.Count(row => !row.IsStructure && row.Action != RebaseTodoAction.Drop);

    /// <summary>Commits the rebase removes.</summary>
    public int DroppedCount => Rows.Count(row => row.Action == RebaseTodoAction.Drop);

    /// <summary>The rows that are commits (label and reset lines are not).</summary>
    public int CommitCount => Rows.Count(row => !row.IsStructure);

    /// <summary>True when the todo only rewords: every commit stays, in its order.</summary>
    public bool ChangesOnlyMessages =>
        Rows.Select(row => row.Hash).SequenceEqual(Original.Select(row => row.Hash))
        && Rows.Zip(Original).All(pair => pair.First.Action == pair.Second.Action
            || pair.First.Action == RebaseTodoAction.Reword)
        && Rows.Any(row => row.Action == RebaseTodoAction.Reword);

    /// <summary>Why the todo cannot be started, null when it can.</summary>
    public string? Problem
    {
        get
        {
            var first = Rows.FirstOrDefault(row => !row.IsStructure && row.Action != RebaseTodoAction.Drop);
            if (first?.Action is RebaseTodoAction.Squash or RebaseTodoAction.Fixup)
            {
                return $"The first commit that is kept cannot be a squash or a fixup: it has {UiTexts.NothingTo("meld")} into";
            }

            return RebaseTodoValidator.FindProblem(ToEntries());
        }
    }

    /// <summary>The todo in the form the engine takes, in replay order.</summary>
    public IReadOnlyList<RebaseTodoEntry> ToEntries() =>
        [
            .. Rows.Select(row => new RebaseTodoEntry(
                row.Hash,
                row.Action,
                row.Action == RebaseTodoAction.Reword ? row.Message : null,
                row.Argument)),
        ];

    /// <summary>The row of the first marked commit in replay order, null when nothing is marked.</summary>
    public int? FirstMarkedIndex
    {
        get
        {
            for (var index = 0; index < Rows.Count; index++)
            {
                if (IsMarked(Rows[index]))
                {
                    return index;
                }
            }

            return null;
        }
    }

    /// <summary>True when the row is a marked commit.</summary>
    public bool IsMarked(RebaseEditorRow row) => row.IsEditable && Marked.Contains(row.Hash);

    /// <summary>Marks or unmarks the highlighted commit and moves down; a merge, label or reset is only passed.</summary>
    public RebaseEditorState ToggleMark()
    {
        if (Selected is not { } row)
        {
            return this;
        }

        var marked = Marked;
        if (row.IsEditable)
        {
            marked = Marked.Contains(row.Hash) ? Marked.Remove(row.Hash) : Marked.Add(row.Hash);
        }

        return MoveTo(SelectedIndex + 1) with { Marked = marked };
    }

    /// <summary>Forgets the marks.</summary>
    public RebaseEditorState ClearMarks() =>
        this with { Marked = [], IsRewordingMarked = false, IsDiscardPending = false };

    /// <summary>Moves the highlight to <paramref name="index"/>, clamped to the rows.</summary>
    public RebaseEditorState MoveTo(int index) =>
        this with
        {
            SelectedIndex = ListViewport.ClampIndex(index, Rows.Count),
            IsDiscardPending = false,
            IsRewordingMarked = false,
        };

    /// <summary>
    /// Moves the marked commits, each by one row per step, so the gaps between them stay; they stop when the first
    /// (up) or last (down) of them is at the end. The highlight stays on the row it was on. With no marks it moves
    /// the highlighted commit <paramref name="delta"/> rows, -1 replaying it earlier (up) and 1 later (down),
    /// stopping at the ends; the highlight follows the commit. At an end nothing moves.
    /// </summary>
    public RebaseEditorState MoveRow(int delta)
    {
        if (Marked.Count > 0)
        {
            return MoveMarked(delta);
        }

        if (Rows.Count == 0 || SelectedIndex < 0 || SelectedIndex >= Rows.Count)
        {
            return this;
        }

        var target = ListViewport.ClampIndex(SelectedIndex + delta, Rows.Count);
        if (target == SelectedIndex)
        {
            return this;
        }

        var rows = Rows.ToList();
        var row = rows[SelectedIndex];
        rows.RemoveAt(SelectedIndex);
        rows.Insert(target, row);
        return this with { Rows = rows, SelectedIndex = target, IsDiscardPending = false };
    }

    /// <summary>
    /// Sets the action of the marked commits and clears the marks, or of the highlighted commit when nothing is marked;
    /// a reword needs a message (<see cref="SaveEdit"/>).
    /// </summary>
    public RebaseEditorState SetAction(RebaseTodoAction action)
    {
        if (action == RebaseTodoAction.Reword)
        {
            return this;
        }

        if (Marked.Count > 0)
        {
            var changed = Rows.Select(candidate => IsMarked(candidate) ? candidate with { Action = action } : candidate);

            return ClearMarks() with { Rows = [.. changed] };
        }

        if (Selected is not { IsEditable: true } row)
        {
            return this;
        }

        var rows = Rows.ToList();
        rows[ListViewport.ClampIndex(SelectedIndex, Rows.Count)] = row with { Action = action };
        return this with { Rows = rows, IsDiscardPending = false };
    }

    /// <summary>Opens the message editor on the highlighted commit with <paramref name="message"/> as text.</summary>
    public RebaseEditorState BeginEdit(string message)
    {
        if (Selected is not { IsEditable: true } row)
        {
            return this;
        }

        var text = Drafts is not null && Drafts.TryGetValue(row.Hash, out var draft) ? draft : message;
        var editor = new MessageEditor();
        editor.SetText(text);
        editor.MarkUndoPoint();
        return this with { Edit = new RebaseMessageEdit(row.Hash, editor, message), IsDiscardPending = false };
    }

    /// <summary>Opens the summary and description boxes on the highlighted commit.</summary>
    public RebaseEditorState BeginSplitEdit(string message) =>
        Selected is { IsEditable: true } row
            ? this with { Edit = RebaseMessageEdit.Split(row.Hash, message), IsDiscardPending = false }
            : this;

    /// <summary>
    /// Closes the message editor and keeps the previous action and message. What was typed is kept as a draft
    /// (<see cref="EditorHosts.Reword"/>: Esc keeps the text) and comes back when the commit is edited again.
    /// </summary>
    public RebaseEditorState CancelEdit()
    {
        if (Edit is not { } edit)
        {
            return this;
        }

        var drafts = Drafts?.ToDictionary() ?? [];
        if (edit.IsChanged && EditorHosts.Reword.Escape == DraftPolicy.Keep)
        {
            drafts[edit.Hash] = edit.Editor.Text;
        }
        else
        {
            drafts.Remove(edit.Hash);
        }

        return this with { Edit = null, Drafts = drafts, IsRewordingMarked = false };
    }

    /// <summary>
    /// Makes the commit being edited a reword with the typed message and closes the editor; a blank message changes
    /// nothing (git refuses it), the editor stays open.
    /// </summary>
    public RebaseEditorState SaveEdit()
    {
        if (Edit is not { } edit || edit.IsBlank)
        {
            return this;
        }

        var index = Rows.ToList().FindIndex(row => row.Hash == edit.Hash);
        if (index < 0)
        {
            return CancelEdit();
        }

        var rows = Rows.ToList();
        rows[index] = rows[index] with { Action = RebaseTodoAction.Reword, Message = edit.Message.TrimEnd() };
        var drafts = Drafts?.Where(draft => draft.Key != edit.Hash).ToDictionary() ?? [];
        return this with { Rows = rows, Edit = null, Drafts = drafts, Marked = Marked.Remove(edit.Hash) };
    }

    /// <summary>Remembers that the user asked to close an edited todo; the next close really closes.</summary>
    public RebaseEditorState AskDiscard() => this with { IsDiscardPending = true };

    // One step at a time: walking from the edge the rows move towards keeps adjacent marks in their order.
    private RebaseEditorState MoveMarked(int delta)
    {
        var rows = Rows.ToList();
        var selected = SelectedIndex;
        var step = Math.Sign(delta);
        var edge = step < 0 ? 0 : rows.Count - 1;
        for (var moved = 0; moved < Math.Abs(delta) && !IsMarked(rows[edge]); moved++)
        {
            for (var offset = 1; offset < rows.Count; offset++)
            {
                var index = step < 0 ? offset : rows.Count - 1 - offset;
                if (!IsMarked(rows[index]))
                {
                    continue;
                }

                var target = index + step;
                (rows[index], rows[target]) = (rows[target], rows[index]);
                selected = Swapped(selected, index, target);
            }
        }

        return this with { Rows = rows, SelectedIndex = selected, IsDiscardPending = false };
    }

    private static int Swapped(int selected, int first, int second)
    {
        if (selected == first)
        {
            return second;
        }

        return selected == second ? first : selected;
    }

    // What the engine would get: a message only counts for a reword, so a kept but unused message is no edit.
    private static RebaseEditorRow Effective(RebaseEditorRow row) =>
        row.Action == RebaseTodoAction.Reword ? row : row with { Message = null };
}
