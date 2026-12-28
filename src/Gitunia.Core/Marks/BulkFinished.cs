using Gitunia.Core.Running;
using Gitunia.Core.Status;
using Gitunia.Core.Workspaces.Tabs;

namespace Gitunia.Core.Marks;

/// <summary>
/// Result: an action on several marked rows finished, wholly or partly. The root posts the text and refreshes the tab.
/// </summary>
/// <param name="TabId">The tab.</param>
/// <param name="Kind">The operation that ends.</param>
/// <param name="Text">What was done and what failed.</param>
/// <param name="Severity">Error when something failed.</param>
/// <param name="Detail">The restore commands, kept in the message history; null when there is none.</param>
/// <param name="Then">The command that asks the next question (rows that need force), null when done.</param>
public sealed record BulkFinished(
    TabId TabId,
    RunningOperationKind Kind,
    string Text,
    StatusSeverity Severity,
    string? Detail = null,
    AppCommand? Then = null) : AppCommand, IOperationResult;
