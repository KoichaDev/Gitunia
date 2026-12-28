using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Gitunia.Core.Diff;

/// <summary>
/// The TextMate grammars, loaded on first use and shared by every diff. Safe to use from any thread: the engine is
/// not, so one line is tokenized at a time.
/// </summary>
public sealed class SyntaxGrammars
{
    // Generous: the first line of a language also compiles its rules (over 100 ms), and a line cut off by the limit
    // loses its colours. It only stops an expression that runs away.
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, IGrammar?> _grammars = new(StringComparer.OrdinalIgnoreCase);
    private RegistryOptions? _options;
    private Registry? _registry;

    /// <summary>The grammar for a file, chosen by its extension; null for an unknown one.</summary>
    public IGrammar? For(string path)
    {
        var extension = Path.GetExtension(path);
        if (extension.Length == 0)
        {
            return null;
        }

        lock (_lock)
        {
            if (!_grammars.TryGetValue(extension, out var grammar))
            {
                // The theme is required by the registry and not used: colours come from the palette.
                _options ??= new RegistryOptions(ThemeName.DarkPlus);
                _registry ??= new Registry(_options);
                var scope = _options.GetScopeByExtension(extension.ToLowerInvariant());
                grammar = string.IsNullOrEmpty(scope) ? null : _registry.LoadGrammar(scope);
                _grammars[extension] = grammar;
            }

            return grammar;
        }
    }

    /// <summary>Tokenizes one line, continuing from the state the line before it left.</summary>
    public ITokenizeLineResult Tokenize(IGrammar grammar, string line, IStateStack? state)
    {
        lock (_lock)
        {
            return grammar.TokenizeLine(line, state, LineTimeLimit);
        }
    }
}
