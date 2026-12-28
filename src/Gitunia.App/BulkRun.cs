using Gitunia.Core.Marks;
using Gitunia.Core.Running;
using Gitunia.Core.Status;
using Gitunia.Core.Text;
using Gitunia.Core.Workspaces.Tabs;

namespace Gitunia.App;

/// <summary>
/// The tally of an action on several rows: a failure is kept with its reason and the rest still runs, and the restore
/// commands of what was done go into one detail line.
/// </summary>
public sealed class BulkRun
{
    private const string CommandSeparator = "; ";

    private readonly List<string> _done = [];
    private readonly List<string> _failed = [];
    private readonly List<string> _restores = [];

    /// <summary>Records a row that was acted on, with the command that takes it back.</summary>
    public void Done(string name, string? restore = null)
    {
        _done.Add(name);
        if (restore is not null)
        {
            _restores.Add(restore);
        }
    }

    /// <summary>Records a row that could not be acted on.</summary>
    public void Failed(string name, Exception exception) => _failed.Add($"{name}: {FailureText.Reason(exception)}");

    /// <summary>The result command: <c>Deleted 3 branches</c>, with what failed.</summary>
    /// <param name="tabId">The tab.</param>
    /// <param name="kind">The operation that ends.</param>
    /// <param name="verb">What was done, such as <c>Deleted</c>.</param>
    /// <param name="noun">One of the things, such as <c>branch</c>.</param>
    /// <param name="nouns">Several of them.</param>
    public BulkFinished Finished(TabId tabId, RunningOperationKind kind, string verb, string noun, string nouns)
    {
        var text = $"{verb} {CountText.Plural(_done.Count, noun, nouns)}";
        var severity = StatusSeverity.Info;
        if (_failed.Count > 0)
        {
            text = $"{text}, {_failed.Count} failed: {string.Join(CommandSeparator, _failed)}";
            severity = StatusSeverity.Error;
        }

        string? detail = null;
        if (_restores.Count > 0)
        {
            detail = UndoNotes.Restore(string.Join(CommandSeparator, _restores));
        }

        return new BulkFinished(tabId, kind, text, severity, detail);
    }
}
