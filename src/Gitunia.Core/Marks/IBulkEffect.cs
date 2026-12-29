using Gitunia.Core.Workspaces.Tabs;

namespace Gitunia.Core.Marks;

/// <summary>
/// An effect that acts on the marked rows. The root reducer clears the tab's marks when a feature returns one, so the
/// marks stay until the action really starts (an <c>n</c> in the confirm keeps them).
/// </summary>
public interface IBulkEffect
{
    /// <summary>The tab whose marks the action used up.</summary>
    TabId TabId { get; }

    /// <summary>False for an effect that also serves the cursor row and this time did not take the marks.</summary>
    bool UsesMarks => true;
}
