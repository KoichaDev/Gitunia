using Gitunia.Core.Editing;
using Gitunia.Core.Effects;
using Gitunia.Core.Keymap;
using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Lists;
using Gitunia.Core.Sidebar;
using Gitunia.Core.Status;
using Gitunia.Core.Text;
using Gitunia.Core.Workspaces;
using Gitunia.Git;
using Gitunia.Git.Rebase;

namespace Gitunia.Core.Rebase;

/// <summary>
/// The interactive rebase's todo editor (ux-workflows.md, workflow 3, "Interactive rebase") as pure transitions
/// <c>(session, command, context) -> (session, effects)</c>. <c>&lt;space&gt;bri</c> reads the commits the target does
/// not have and opens a modal list of them in replay order. Each commit gets an action (pick, reword, squash, fixup,
/// drop), commits move up and down, a reword opens the multi-line message editor, and <c>Enter</c> asks for a Confirm
/// that names what is kept and dropped and the undo, then hands the todo to the engine. A stop on conflicts is the
/// in-progress rebase of workflow 4. While the editor is open it consumes every action; the Confirm opens on top of
/// it, so declining keeps the todo.
/// </summary>
public static class RebaseEditorReducer
{
    /// <summary>Shown when the state changed while the todo was open or being read.</summary>
    public static readonly string ChangedNotice =
        $"The tab changed while the todo was open: {UiTexts.NothingWas("rebased")}";

    /// <summary>Shown when the confirm dialog does not fit the screen.</summary>
    public static readonly string TooSmallNotice = $"The screen is too small to ask: {UiTexts.NothingWas("rebased")}";

    /// <summary>Shown when the range holds no commit.</summary>
    public static readonly string EmptyRangeNotice =
        $"{UiTexts.Nothing("rebase")}: the branch has no commits the target lacks";

    /// <summary>Shown when a reword is saved without a message.</summary>
    public const string BlankMessageNotice = "A reword needs a message: type one, or press Esc to cancel";

    /// <summary>How the whole history is named in messages.</summary>
    public const string RootLabel = "the root";

    /// <summary>Shown when a reword from the graph is saved without a change.</summary>
    public static readonly string UnchangedMessageNotice =
        $"{UiTexts.Unchanged("Message")}: {UiTexts.NothingWas("rebased")}";

    /// <summary>Shown on the first Esc of an edited message that was opened from the graph.</summary>
    public const string DiscardMessageNotice = "Press Esc again to discard the new message";

    private const string BusyNotice = "Busy: another operation of this tab is still running";
    private const string SelectNotice = "Select a commit (graph) or a branch or tag (sidebar) to rebase onto";

    /// <summary>Applies a command.</summary>
    /// <param name="session">The session before.</param>
    /// <param name="command">What happened.</param>
    /// <param name="context">The tab the command is for and the facts around it.</param>
    public static RebaseEditorUpdate Reduce(
        RebaseEditorSession session,
        RebaseEditorCommand command,
        RebaseEditorContext context) => command switch
    {
        RebaseEditorActionPressed pressed => Press(session, pressed, context),
        RebaseEditorFinished finished => Finished(session, finished),
        RebaseEditorKeyTyped typed => TypeKey(session, typed.Key, context),
        RebaseEditorTextInput input => TextInput(session, input, context),
        RebaseEditorMessageRead read => MessageRead(session, read),
        RebaseEditorNotStarted notStarted => NotStarted(session, notStarted, context),
        RebaseEditorOpenRequested open => Open(session, open, context),
        RebaseEditorRewordPlanned planned => OpenReword(session, planned.Plan, context),
        RebaseEditorRangeRead read => RangeRead(session, read, context),
        RebaseEditorReadCancelled => Done(session with { IsReading = false }),
        RebaseEditorReadFailed failed => Done(session with { IsReading = false }, Post(failed.Text, failed.Severity)),
        RebaseEditorRowClicked clicked => ClickRow(session, clicked.Index),
        RebaseEditorStartConfirmed confirmed => Start(session, confirmed.State, context),
        _ => throw new UnhandledCommandException(command),
    };

    /// <summary>The tab of the open editor was closed: it closes and leaves the message mode.</summary>
    /// <param name="session">The session before.</param>
    public static RebaseEditorUpdate Closed(RebaseEditorSession session) => Close(session);

    /// <summary>The tab-closed cleanup of the session: closes the editor when its tab is gone, else null.</summary>
    /// <param name="session">The session before.</param>
    /// <param name="workspace">The workspace after the tab command.</param>
    public static RebaseEditorUpdate? OnTabClosed(RebaseEditorSession session, Workspace workspace) =>
        session.Editor is { } todo && workspace.FindTab(todo.TabId) is null ? Close(session) : null;

    private static PostStatusEffect Post(string text, StatusSeverity severity = StatusSeverity.Warning) =>
        new(text, severity);

    private static RebaseEditorUpdate Done(RebaseEditorSession session, params AppEffect[] effects) =>
        new(session, [.. effects]);

    private static RebaseEditorUpdate With(RebaseEditorSession session, RebaseEditorState state) =>
        Done(session with { Editor = state });

    // Why a rebase onto the selection (or of the whole history) cannot start: the same refusals as the plain rebase.
    private static RebaseEditorUpdate Open(
        RebaseEditorSession session,
        RebaseEditorOpenRequested open,
        RebaseEditorContext context)
    {
        if (session.IsOpen || session.IsReading || context.IsOverlayOpen)
        {
            return Done(session);
        }

        var chosen = open.Selection;
        var isTarget = chosen.RowKind is null or SidebarRowKind.LocalBranch or SidebarRowKind.RemoteBranch
            or SidebarRowKind.Tag;
        if (!open.IsRoot && (!isTarget || chosen.CommitHash is null))
        {
            return Done(session, Post(SelectNotice));
        }

        var hash = open.IsRoot ? null : chosen.CommitHash;
        var tab = context.Tab;
        if (context.IsBusy)
        {
            return Done(session, Post(BusyNotice));
        }

        if (RebaseGuard.Refusal(tab, hash) is { } refusal)
        {
            return Done(session, Post(refusal));
        }

        var label = open.IsRoot ? RootLabel : chosen.Name ?? ShortHash.Of(hash!);
        var next = session with { Generation = session.Generation + 1, IsReading = true };
        var effect = new ReadRebaseRangeEffect(
            tab.Id,
            tab.Location,
            next.Generation,
            hash,
            label,
            tab.Head!.BranchName!,
            tab.Head.CommitHash!);

        return Done(next, effect);
    }

    // The quick rebase plan already holds the range and the full message, so nothing more is read.
    private static RebaseEditorUpdate OpenReword(
        RebaseEditorSession session,
        QuickRebasePlan plan,
        RebaseEditorContext context)
    {
        var tab = context.Tab;
        if (session.IsOpen
            || session.IsReading
            || !context.IsActive
            || context.IsOverlayOpen
            || !string.Equals(tab.Head?.CommitHash, plan.Head, StringComparison.Ordinal)
            || RebaseGuard.Refusal(tab, null, messagesOnly: true) is not null)
        {
            return Done(session, Post(RebaseReducer.ChangedNotice));
        }

        var label = plan.Base.Onto is { } onto ? ShortHash.Of(onto) : RootLabel;
        var todo = RebaseEditorState.Create(tab.Id, tab.Head!.BranchName!, label, plan.Base, plan.Head, plan.Range);
        var index = plan.Range.ToList().FindIndex(item => item.Hash == plan.Commit && !item.Action.IsStructure());
        var state = todo.MoveTo(index) with { IsDirectReword = true };

        var split = state.BeginSplitEdit(plan.Message);

        return Done(session with { Editor = split }, new SetKeyModeEffect(KeyMode.Insert));
    }

    // The range was read for the state of a moment ago.
    private static RebaseEditorUpdate RangeRead(
        RebaseEditorSession session,
        RebaseEditorRangeRead read,
        RebaseEditorContext context)
    {
        var ended = session with { IsReading = false };
        if (read.Generation != session.Generation)
        {
            return Done(ended);
        }

        var tab = context.Tab;
        if (context.IsOverlayOpen
            || !string.Equals(tab.Head?.CommitHash, read.State.OldTip, StringComparison.Ordinal)
            || RebaseGuard.Refusal(tab, read.TargetHash) is not null)
        {
            return Done(ended, Post(ChangedNotice));
        }

        if (read.State.Rows.Count == 0)
        {
            return Done(ended, Post(EmptyRangeNotice));
        }

        return With(ended, read.State);
    }

    private static RebaseEditorUpdate Press(
        RebaseEditorSession session,
        RebaseEditorActionPressed pressed,
        RebaseEditorContext context)
    {
        if (session.Editor is not { } state)
        {
            return Done(session);
        }

        return state.Edit is null
            ? InList(session, state, pressed, context)
            : InMessage(session, state, pressed.Action, context);
    }

    private static RebaseEditorUpdate InList(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorActionPressed pressed,
        RebaseEditorContext context)
    {
        var action = pressed.Action;
        var count = Math.Max(1, pressed.Count ?? 1);
        var isBack = action == ActionIds.Cancel || action == ActionIds.NavigateBack;
        if (isBack && state.Marked.Count > 0)
        {
            return With(session, state.ClearMarks());
        }

        if (action == ActionIds.Cancel || action == ActionIds.NavigateBack || action == ActionIds.AppQuit)
        {
            return RequestClose(session, state);
        }

        if (action == ActionIds.MarkToggle)
        {
            return With(session, state.ToggleMark());
        }

        if (action == ActionIds.RebaseEditorPick)
        {
            return With(session, state.SetAction(RebaseTodoAction.Pick));
        }

        if (action == ActionIds.RebaseEditorSquash)
        {
            return With(session, state.SetAction(RebaseTodoAction.Squash));
        }

        if (action == ActionIds.RebaseEditorFixup)
        {
            return With(session, state.SetAction(RebaseTodoAction.Fixup));
        }

        if (action == ActionIds.RebaseEditorDrop)
        {
            return With(session, state.SetAction(RebaseTodoAction.Drop));
        }

        if (action == ActionIds.RebaseEditorMoveUp)
        {
            return With(session, state.MoveRow(-count));
        }

        if (action == ActionIds.RebaseEditorMoveDown)
        {
            return With(session, state.MoveRow(count));
        }

        if (action == ActionIds.RebaseEditorReword)
        {
            return Reword(session, state, context);
        }

        if (action == ActionIds.RebaseEditorStart)
        {
            return Ask(session, state, context);
        }

        var moves = ListMotion.TryMove(
            action,
            pressed.Count,
            state.SelectedIndex,
            state.Rows.Count,
            pressed.PageRows,
            out var target);

        return moves ? With(session, state.MoveTo(target)) : Done(session);
    }

    private static RebaseEditorUpdate InMessage(
        RebaseEditorSession session,
        RebaseEditorState state,
        ActionId action,
        RebaseEditorContext context)
    {
        if (action == ActionIds.RebaseEditorMessageSave)
        {
            if (state.Edit!.IsBlank)
            {
                return Done(session, Post(BlankMessageNotice));
            }

            if (state.IsDirectReword)
            {
                return SaveDirectReword(session, state, context);
            }

            return Saved(session, state.SaveEdit(), context);
        }

        if (action == ActionIds.RebaseEditorMessageSwitch)
        {
            if (!state.IsDirectReword)
            {
                return Edit(session, state, new TextKeyTyped(new KeyEvent(KeyNames.Tab)));
            }

            var switched = state with { Edit = state.Edit!.Switch(), IsDiscardPending = false };

            return Done(session with { Editor = switched });
        }

        if (action == ActionIds.RebaseEditorMessageNewLine)
        {
            // Enter on the summary saves, as in a commit panel with a title and a description.
            if (state.Edit is { IsSummary: true })
            {
                return InMessage(session, state, ActionIds.RebaseEditorMessageSave, context);
            }

            return Edit(session, state, new TextKeyTyped(new KeyEvent(KeyNames.Enter)));
        }

        if (EditorActions.CommandOf(action) is { } command)
        {
            return Edit(session, state, new TextCommandRun(command));
        }

        if (action == ActionIds.Cancel || action == ActionIds.NavigateBack)
        {
            if (state.IsDirectReword)
            {
                return LeaveDirectReword(session, state);
            }

            return Done(session with { Editor = state.CancelEdit() }, new SetKeyModeEffect(KeyMode.Normal));
        }

        return Done(session);
    }

    // No Confirm: a reword changes no file and the report names the undo.
    private static RebaseEditorUpdate SaveDirectReword(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorContext context)
    {
        if (!state.Edit!.IsChanged)
        {
            var closed = Close(session);

            return closed with { Effects = [.. closed.Effects, Post(UnchangedMessageNotice)] };
        }

        var saved = state.SaveEdit() with { IsDirectReword = false };
        var started = Start(session with { Editor = saved }, saved, context);

        return started with { Effects = [new SetKeyModeEffect(KeyMode.Normal), .. started.Effects] };
    }

    // There is no todo to go back to, so Esc closes everything; a changed message takes a second press.
    private static RebaseEditorUpdate LeaveDirectReword(RebaseEditorSession session, RebaseEditorState state)
    {
        if (state.Edit!.IsChanged && !state.IsDiscardPending)
        {
            return Done(session with { Editor = state.AskDiscard() }, Post(DiscardMessageNotice));
        }

        return Close(session);
    }

    private static RebaseEditorUpdate TypeKey(
        RebaseEditorSession session,
        KeyEvent key,
        RebaseEditorContext context)
    {
        if (session.Editor is not { Edit: not null } state || !context.IsActive)
        {
            return Done(session);
        }

        return Edit(session, state, new TextKeyTyped(key));
    }

    private static RebaseEditorUpdate TextInput(
        RebaseEditorSession session,
        RebaseEditorTextInput input,
        RebaseEditorContext context)
    {
        if (session.Editor is not { Edit: { } edit } state || !context.IsActive)
        {
            return Done(session);
        }

        return Edit(session, state with { Edit = edit with { Top = input.Top } }, input.Input);
    }

    private static RebaseEditorUpdate Edit(
        RebaseEditorSession session,
        RebaseEditorState state,
        TextEditorEvent input)
    {
        var edit = state.Edit!.Apply(input, out var effects);

        var next = state with { Edit = edit, IsDiscardPending = false };

        return Done(session with { Editor = next }, effects);
    }

    private static RebaseEditorUpdate ClickRow(RebaseEditorSession session, int index) =>
        session.Editor is { Edit: null } state ? With(session, state.MoveTo(index)) : Done(session);

    // An edited todo is not thrown away by one stray Esc: the first press warns, the second closes.
    private static RebaseEditorUpdate RequestClose(RebaseEditorSession session, RebaseEditorState state)
    {
        if ((state.IsModified || state.HasDrafts) && !state.IsDiscardPending)
        {
            return With(session, state.AskDiscard());
        }

        return Close(session);
    }

    private static RebaseEditorUpdate Close(RebaseEditorSession session)
    {
        var closed = session with { Editor = null, Generation = session.Generation + 1 };

        return session.IsEditingMessage ? Done(closed, new SetKeyModeEffect(KeyMode.Normal)) : Done(closed);
    }

    // With marks the reword goes through them in replay order, one message editor each.
    private static RebaseEditorUpdate Reword(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorContext context)
    {
        if (session.IsReading || state.FirstMarkedIndex is not { } index)
        {
            return BeginReword(session, state, context);
        }

        var queued = state.MoveTo(index) with { IsRewordingMarked = true };

        return BeginReword(session with { Editor = queued }, queued, context);
    }

    // A saved message ends the Insert mode, or opens the next marked commit.
    private static RebaseEditorUpdate Saved(
        RebaseEditorSession session,
        RebaseEditorState saved,
        RebaseEditorContext context)
    {
        var next = session with { Editor = saved };
        var normal = new SetKeyModeEffect(KeyMode.Normal);
        if (!saved.IsRewordingMarked || saved.FirstMarkedIndex is null)
        {
            return Done(next with { Editor = saved with { IsRewordingMarked = false } }, normal);
        }

        var following = Reword(next, saved, context);

        return following with { Effects = [normal, .. following.Effects] };
    }

    // The editor starts with the commit's full message, not only its subject, so the body is not lost by a reword.
    private static RebaseEditorUpdate BeginReword(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorContext context)
    {
        if (state.Selected is not { IsEditable: true } row || session.IsReading)
        {
            return Done(session);
        }

        if (row.Message is { } message)
        {
            return OpenMessage(session, state, message);
        }

        if (!ObjectId.TryParse(row.Hash, out var id))
        {
            return OpenMessage(session, state, row.Subject);
        }

        var next = session with { Generation = session.Generation + 1, IsReading = true };
        var effect = new ReadRebaseMessageEffect(
            context.Tab.Id,
            context.Tab.Location,
            next.Generation,
            row.Hash,
            id,
            row.Subject);

        return Done(next, effect);
    }

    private static RebaseEditorUpdate MessageRead(RebaseEditorSession session, RebaseEditorMessageRead read)
    {
        var ended = session with { IsReading = false };
        if (read.Generation != session.Generation
            || session.Editor is not { Edit: null } state
            || state.Selected?.Hash != read.Hash)
        {
            return Done(ended);
        }

        return OpenMessage(ended, state, read.Text);
    }

    private static RebaseEditorUpdate OpenMessage(
        RebaseEditorSession session,
        RebaseEditorState state,
        string message) =>
        Done(session with { Editor = state.BeginEdit(message) }, new SetKeyModeEffect(KeyMode.Insert));

    private static RebaseEditorUpdate Ask(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorContext context)
    {
        if (state.Problem is { } problem)
        {
            return Done(session, Post(problem));
        }

        if (state.Rows.Count == 0)
        {
            return Done(session);
        }

        var tab = context.Tab;
        var note = state.ChangesOnlyMessages
            ? RebaseGuard.RewordChangesNote(tab)
            : RebaseGuard.AutoStashNote(tab);
        var confirm = RebaseEditorTexts.ConfirmFor(state, RebaseReducer.CurrentBranch(tab.Refs), note);

        var accepted = new RebaseEditorStartConfirmed(tab.Id, state);

        return Done(session, new ShowConfirmEffect(confirm, accepted, TooSmallNotice));
    }

    // The Confirm outlives nothing but a moment, yet the tab can have changed under it.
    private static RebaseEditorUpdate Start(
        RebaseEditorSession session,
        RebaseEditorState state,
        RebaseEditorContext context)
    {
        var tab = context.Tab;
        if (context.IsBusy)
        {
            return Done(session, Post($"{BusyNotice}; {UiTexts.NothingWas("rebased")}"));
        }

        var moved = !string.Equals(tab.Head?.CommitHash, state.OldTip, StringComparison.Ordinal);
        var refusal = RebaseGuard.Refusal(tab, state.Base.Onto, state.ChangesOnlyMessages);
        if (moved || refusal is not null)
        {
            return Done(session, Post(refusal ?? ChangedNotice));
        }

        var closed = Close(session);

        return new RebaseEditorUpdate(
            closed.Session,
            [.. closed.Effects, new RunInteractiveRebaseEffect(tab.Id, tab.Location, state)]);
    }

    private static RebaseEditorUpdate Finished(RebaseEditorSession session, RebaseEditorFinished finished)
    {
        var report = RebaseEditorTexts.ReportOf(finished.State, finished.Result);

        return Done(
            session,
            new PostStatusEffect(report.Text, report.Severity, report.Detail),
            new RefreshTabEffect(finished.TabId));
    }

    // Nothing ran: the todo comes back so the work of editing it is not lost.
    private static RebaseEditorUpdate NotStarted(
        RebaseEditorSession session,
        RebaseEditorNotStarted notStarted,
        RebaseEditorContext context)
    {
        var post = Post(notStarted.Text, StatusSeverity.Error);
        if (session.IsOpen || context.IsOverlayOpen)
        {
            return Done(session, post);
        }

        return Done(session with { Editor = notStarted.State }, post);
    }
}
