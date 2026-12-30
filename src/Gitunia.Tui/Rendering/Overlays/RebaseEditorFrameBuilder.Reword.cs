using Gitunia.Core.Rebase;
using Gitunia.Core.Text;
using Gitunia.Tui.Rendering.Graph;
using Gitunia.Tui.Rendering.Styling;

namespace Gitunia.Tui.Rendering.Overlays;

// The reword from the graph: a summary box over a description box, in the middle of the screen.
public static partial class RebaseEditorFrameBuilder
{
    private const string SummaryHeading = "Reword commit";
    private const string DescriptionHeading = "Commit description";

    // The share of the screen the boxes take, in percent, and the width they keep on a screen that can hold it.
    private const int RewordWidthShare = 70;
    private const int RewordHeightShare = 40;
    private const int PreferredRewordWidth = 100;
    private const int RewordScreenMargin = 4;

    // The two rules of the summary box, its text and the two rules of the description box.
    private const int RewordChromeRows = 5;

    private static int RewordWidth(int screenWidth) => Math.Min(
        screenWidth - RewordScreenMargin,
        Math.Max(PreferredRewordWidth, screenWidth * RewordWidthShare / 100));

    private static int DescriptionRows(int screenHeight) => Math.Min(
        screenHeight - ScreenMargin - RewordChromeRows,
        Math.Max(MaximumMessageRows, screenHeight * RewordHeightShare / 100));

    private static int EditWidth(RebaseMessageEdit edit, int screenWidth) =>
        edit.IsSplit ? RewordWidth(screenWidth) : FrameWidth(screenWidth);

    private static OverlayFrame? BuildReword(
        RebaseMessageEdit edit,
        int screenWidth,
        int screenHeight,
        GraphGlyphSet glyphs)
    {
        var width = RewordWidth(screenWidth);
        var rows = DescriptionRows(screenHeight);
        if (edit.Other is not { } other || width < OverlayBox.MinimumWidth || rows < 1)
        {
            return null;
        }

        var summary = edit.IsSummary ? edit.Editor : other;
        var description = edit.IsSummary ? other : edit.Editor;
        var note = edit.IsBlank ? BlankMessageHint : $"{summary.Text.Length}";
        var top = edit.IsSummary ? 0 : ShownTop(edit, rows);
        var lines = new List<StyledLine>
        {
            OverlayBox.Top($"{SummaryHeading} {ShortHash.Of(edit.Hash)}", note, edit.IsSummary, width, glyphs),
        };
        AddBox(lines, summary, 1, 0, edit.IsSummary, width, glyphs);
        lines.Add(OverlayBox.Bottom(width, glyphs, edit.IsSummary));
        lines.Add(OverlayBox.Top(DescriptionHeading, string.Empty, !edit.IsSummary, width, glyphs));
        AddBox(lines, description, rows, top, !edit.IsSummary, width, glyphs);
        lines.Add(OverlayBox.Bottom(width, glyphs, !edit.IsSummary));

        var line = Math.Max(0, (screenHeight - lines.Count) / 2);

        return new OverlayFrame((screenWidth - width) / 2, line, lines);
    }
}
