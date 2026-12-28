using Gitunia.Core.Config.Models;
using Gitunia.Core.Diff;
using Gitunia.Core.Themes;
using Gitunia.Platform;
using Gitunia.Tui.Rendering.Styling;
using Gitunia.Tui.Views.Theme;
using Terminal.Gui.Drawing;
using Xunit;
using Attribute = Terminal.Gui.Drawing.Attribute;
using StyledSegment = Gitunia.Tui.Rendering.Styling.StyledSegment;

namespace Gitunia.Tui.Tests.Views.Theme;

[Trait("Os", "Independent")]
public sealed class SyntaxColourTests
{
    private const double ReadableRatio = 4.5;

    private static readonly ThemeCatalog Themes = new(
        Path.Combine(Path.GetTempPath(), $"gitunia-no-themes-{Guid.NewGuid():N}"));

    private static readonly SegmentHighlight[] Highlights =
        [new(false, false), new(true, true), new(true, false), new(true, true, true)];

    public static TheoryData<string> Names => ["dark", "light", .. BuiltInThemes.Names];

    public static TheoryData<string> Terminals => [.. SamplePalettes.Names];

    [Theory]
    [MemberData(nameof(Names))]
    public void GivenAScheme_WhenColouringCodeOnADiffLine_ThenItIsReadable(string name)
    {
        var colors = PaletteTable.For(SettingsOf(name));

        Assert.Empty(Unreadable(colors, ReadableRatio));
    }

    [Theory]
    [MemberData(nameof(Terminals))]
    public void GivenATerminalScheme_WhenColouringCodeAtHighContrast_ThenItIsReadable(string name)
    {
        var colors = PaletteTable.For(
            new PaletteSettings(ColorDepth.TrueColor, false, TerminalColors: SamplePalettes.Get(name))
            {
                Contrast = ContrastLevel.Readable,
            });

        Assert.Empty(Unreadable(colors, ReadableRatio));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void GivenAScheme_WhenDrawingAnAddedLine_ThenItHasATintAndKindsDiffer(string name)
    {
        var colors = PaletteTable.For(SettingsOf(name));
        var text = For(SyntaxKind.Text, SegmentRole.DiffAdded, LineTint.Added, colors);
        var keyword = For(SyntaxKind.Keyword, SegmentRole.DiffAdded, LineTint.Added, colors);
        var removed = For(SyntaxKind.Text, SegmentRole.DiffRemoved, LineTint.Removed, colors);
        var word = For(SyntaxKind.Text, SegmentRole.DiffAddedWord, LineTint.Added, colors);

        Assert.Equal(colors.AddedLine, text.Background);
        Assert.Equal(colors.RemovedLine, removed.Background);
        Assert.Equal(colors.AddedWord, word.Background);
        Assert.NotEqual(text.Background, word.Background);
        Assert.NotEqual(text.Foreground, keyword.Foreground);
    }

    [Theory]
    [InlineData(ColorDepth.Ansi16)]
    [InlineData(ColorDepth.None)]
    public void GivenNoTints_WhenDrawingCode_ThenItLooksAsTheWholeLineDid(ColorDepth depth)
    {
        var colors = PaletteTable.For(new PaletteSettings(depth, false));
        var code = For(SyntaxKind.Keyword, SegmentRole.DiffAdded, LineTint.Added, colors);
        var plain = new StyledSegment("x", SegmentRole.DiffAdded);
        var line = Palette.For(plain, new SegmentHighlight(false, false), colors);

        Assert.Equal(line, code);
    }

    private static List<string> Unreadable(PaletteTable colors, double minimum)
    {
        var failures = new List<string>();
        (SegmentRole Role, LineTint Tint)[] lines =
        [
            (SegmentRole.DiffAdded, LineTint.Added),
            (SegmentRole.DiffRemoved, LineTint.Removed),
            (SegmentRole.DiffAddedWord, LineTint.Added),
            (SegmentRole.DiffRemovedWord, LineTint.Removed),
        ];
        foreach (var kind in Enum.GetValues<SyntaxKind>().Where(kind => kind != SyntaxKind.None))
        {
            foreach (var (role, tint) in lines)
            {
                foreach (var highlight in Highlights)
                {
                    var attribute = Palette.For(Code(kind, role, tint), highlight, colors);
                    var ratio = RatioOf(attribute);

                    // Default text is the terminal's own colour, which these schemes do not know.
                    if (attribute.Foreground != Color.None && ratio < minimum)
                    {
                        failures.Add($"{kind} on {role} (selected={highlight.IsSelected}): {ratio:F2}");
                    }
                }
            }
        }

        return failures;
    }

    private static Attribute For(SyntaxKind kind, SegmentRole role, LineTint tint, PaletteTable colors) =>
        Palette.For(Code(kind, role, tint), new SegmentHighlight(false, false), colors);

    private static StyledSegment Code(SyntaxKind kind, SegmentRole role, LineTint tint) =>
        new("x", role, Syntax: kind, Tint: tint);

    private static double RatioOf(Attribute attribute)
    {
        var first = LuminanceOf(attribute.Foreground);
        var second = LuminanceOf(attribute.Background);

        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double LuminanceOf(Color color) =>
        (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

    private static double Linear(int channel)
    {
        var value = channel / 255.0;

        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    // The schemes forced against the other background paint their own page, so default text is a known colour.
    private static PaletteSettings SettingsOf(string name) => name switch
    {
        "dark" => new PaletteSettings(ColorDepth.TrueColor, false, PaintsBase: true),
        "light" => new PaletteSettings(ColorDepth.TrueColor, true, PaintsBase: true),
        _ => new PaletteSettings(ColorDepth.TrueColor, false, true, Themes.Find(name, [])),
    };
}
