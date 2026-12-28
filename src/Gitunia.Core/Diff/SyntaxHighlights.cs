using TextMateSharp.Grammars;

namespace Gitunia.Core.Diff;

/// <summary>
/// The coloured stretches of the code of one diff pane. A hunk (or a whole file) is tokenized the first time one of
/// its rows is asked for, on a worker thread: the caller waits for it only briefly and hears of the rest through
/// <see cref="Completed"/>. A hunk that starts inside a comment or a string spanning lines is coloured as if it did
/// not, since the lines before it are not part of the diff.
/// </summary>
/// <param name="grammars">The grammars, shared between panes.</param>
/// <param name="patience">
/// How long a call waits for a hunk; <see cref="Timeout.InfiniteTimeSpan"/> for all of it.
/// </param>
public sealed class SyntaxHighlights(SyntaxGrammars grammars, TimeSpan patience)
{
    /// <summary>A longer line is left plain.</summary>
    public const int MaximumLineLength = 2000;

    /// <summary>Rows of one hunk or file that are tokenized; the ones after stay plain.</summary>
    public const int MaximumBlockRows = 20_000;

    private const int ProgressRows = 500;

    private DocumentSpans? _current;

    /// <summary>More spans are ready than the last calls returned. Raised on a worker thread.</summary>
    public event Action? Completed;

    /// <summary>
    /// The stretches of <paramref name="row"/>, ascending; empty for a row that is not code, for a file of an unknown
    /// type, and while the row is still being tokenized. Call from one thread.
    /// </summary>
    public IReadOnlyList<SyntaxSpan> SpansOf(DiffDocument document, int row)
    {
        if (row < 0 || row >= document.Rows.Count || !IsCode(document.Rows[row].Kind))
        {
            return [];
        }

        if (_current is null || !ReferenceEquals(_current.Document, document))
        {
            _current?.Abandon();
            _current = new DocumentSpans(document);
        }

        if (!_current.IsStarted(row))
        {
            Start(_current, row);
        }

        return _current.SpansOf(row);
    }

    private static bool IsCode(DiffRowKind kind) => kind is DiffRowKind.Context
        or DiffRowKind.Added
        or DiffRowKind.Removed
        or DiffRowKind.Content
        or DiffRowKind.NoNewline;

    private void Start(DocumentSpans spans, int row)
    {
        var rows = spans.Document.Rows;
        var first = row;
        while (first > 0 && IsCode(rows[first - 1].Kind))
        {
            first--;
        }

        var end = row + 1;
        while (end < rows.Count && IsCode(rows[end].Kind))
        {
            end++;
        }

        spans.MarkStarted(first, end);
        var work = Task.Run(() => Tokenize(spans, first, end));

        // One wait that ran out is enough: further hunks of the same frame do not add to the delay.
        if (spans.Late is { IsCompleted: false } || !work.Wait(patience))
        {
            spans.Late = work;
            work.ContinueWith(
                _ => Completed?.Invoke(),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }

    private void Tokenize(DocumentSpans spans, int first, int end)
    {
        try
        {
            TokenizeRows(spans, first, Math.Min(end, first + MaximumBlockRows));
        }
        catch (Exception)
        {
            // Colour is an extra: a grammar the engine fails on, or a missing native library, leaves the text plain.
        }
    }

    private void TokenizeRows(DocumentSpans spans, int first, int end)
    {
        var document = spans.Document;
        var fileIndex = document.Rows[first].FileIndex;
        var path = document.ContentPath ?? (fileIndex < 0 ? null : document.FilePaths[fileIndex][0]);
        if (path is null || grammars.For(path) is not { } grammar)
        {
            return;
        }

        // The old and the new side are two texts, each with its own state.
        IStateStack? oldState = null;
        IStateStack? newState = null;
        for (var row = first; row < end && !spans.IsAbandoned; row++)
        {
            var (kind, text) = (document.Rows[row].Kind, document.Rows[row].Text);
            if (kind == DiffRowKind.NoNewline || text.Length > MaximumLineLength)
            {
                continue;
            }

            var line = text.TrimEnd('\r');
            var isOld = kind == DiffRowKind.Removed;
            var result = grammars.Tokenize(grammar, line, isOld ? oldState : newState);
            if (isOld)
            {
                oldState = result.RuleStack;
            }
            else
            {
                if (kind == DiffRowKind.Context)
                {
                    var isSameState = Equals(oldState, newState);
                    oldState = isSameState ? result.RuleStack : grammars.Tokenize(grammar, line, oldState).RuleStack;
                }

                newState = result.RuleStack;
            }

            spans.Set(row, SpansOfTokens(line, result.Tokens));
            if ((row - first) % ProgressRows == ProgressRows - 1)
            {
                Completed?.Invoke();
            }
        }
    }

    // Neighbouring tokens of one kind become one span; plain text gets none.
    private static List<SyntaxSpan> SpansOfTokens(string line, IToken[] tokens)
    {
        var spans = new List<SyntaxSpan>();
        foreach (var token in tokens)
        {
            var start = Math.Min(token.StartIndex, line.Length);
            var end = Math.Min(token.EndIndex, line.Length);
            if (end <= start)
            {
                continue;
            }

            var kind = SyntaxScopes.KindOf(token.Scopes, line.AsSpan(start, end - start));
            if (kind == SyntaxKind.Text)
            {
                continue;
            }

            if (spans.Count > 0 && spans[^1].End == start && spans[^1].Kind == kind)
            {
                spans[^1] = spans[^1] with { Length = end - spans[^1].Start };
            }
            else
            {
                spans.Add(new SyntaxSpan(start, end - start, kind));
            }
        }

        return spans;
    }

    // What is known about one document; the rows are written by the workers and read by the caller.
    private sealed class DocumentSpans(DiffDocument document)
    {
        private readonly IReadOnlyList<SyntaxSpan>?[] _spans = new IReadOnlyList<SyntaxSpan>?[document.Rows.Count];
        private readonly bool[] _started = new bool[document.Rows.Count];
        private volatile bool _isAbandoned;

        public DiffDocument Document { get; } = document;

        public bool IsAbandoned => _isAbandoned;

        /// <summary>The last work a call did not wait for.</summary>
        public Task? Late { get; set; }

        public void Abandon() => _isAbandoned = true;

        public bool IsStarted(int row) => _started[row];

        public void MarkStarted(int first, int end) => Array.Fill(_started, true, first, end - first);

        public IReadOnlyList<SyntaxSpan> SpansOf(int row) => Volatile.Read(ref _spans[row]) ?? [];

        public void Set(int row, IReadOnlyList<SyntaxSpan> spans) => Volatile.Write(ref _spans[row], spans);
    }
}
