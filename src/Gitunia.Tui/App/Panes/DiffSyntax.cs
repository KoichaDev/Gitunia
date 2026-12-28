using Gitunia.App;
using Gitunia.Core.Diff;
using Gitunia.Tui.Views.Lists;

namespace Gitunia.Tui.App.Panes;

/// <summary>
/// Gives the diff panes their syntax colours: one set of grammars for all of them, and each pane redrawn on the UI
/// thread when colours it did not wait for are ready.
/// </summary>
/// <param name="ui">Runs the redraw on the UI thread.</param>
public sealed class DiffSyntax(IUiInvoker ui)
{
    // Long enough that a usual hunk is coloured on its first draw, short enough not to be felt.
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(20);

    private readonly SyntaxGrammars _grammars = new();

    /// <summary>Colours the code <paramref name="source"/> shows from now on.</summary>
    public void Colour(DiffListSource source)
    {
        var highlights = new SyntaxHighlights(_grammars, Patience);
        highlights.Completed += () => ui.Post(source.Redraw);
        source.Syntax = highlights;
    }
}
