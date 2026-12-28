namespace Gitunia.Core.DiffPane;

/// <summary>
/// The steps of the one key that changes the diff's layout: unified, side by side, side by side zoomed, then unified
/// again.
/// </summary>
public static class DiffLayoutCycle
{
    /// <summary>The layout after <paramref name="current"/>. Unified but zoomed keeps the zoom for side by side.</summary>
    public static DiffLayout Next(DiffLayout current)
    {
        if (!current.IsSideBySide)
        {
            return current with { IsSideBySide = true };
        }

        return current.IsZoomed ? new DiffLayout(false, false) : current with { IsZoomed = true };
    }
}
