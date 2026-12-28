namespace Gitunia.Core.DiffPane;

/// <summary>How a diff is laid out: unified or side by side, and whether it takes the whole view.</summary>
/// <param name="IsSideBySide">Side by side is on (a narrow pane still shows unified rows).</param>
/// <param name="IsZoomed">The diff is zoomed.</param>
public readonly record struct DiffLayout(bool IsSideBySide, bool IsZoomed);
