namespace Gitunia.Core.Diff;

/// <summary>Turns the TextMate scopes of a token into the kind that colours it.</summary>
public static class SyntaxScopes
{
    private const char ScopeSeparator = '.';

    // The C# and Java grammars give type names this scope, without a part that tells them from the keywords under it.
    private static readonly string[] TypeNames = ["storage.type.cs", "storage.type.java"];

    // Code inside a string or a text: what is in it is not coloured as the string around it.
    private static readonly string[] Embedded = ["meta.interpolation", "meta.template.expression", "meta.embedded"];

    private static readonly ScopeKind[] Kinds =
    [
        new("constant.character.escape", SyntaxKind.StringLiteral),
        new("string", SyntaxKind.StringLiteral),
        new("punctuation.definition.string", SyntaxKind.StringLiteral),
        new("markup.inline.raw", SyntaxKind.StringLiteral),
        new("constant.numeric", SyntaxKind.Number),
        new("constant.language", SyntaxKind.Number),
        new("keyword", SyntaxKind.Keyword),
        new("storage", SyntaxKind.Keyword),
        new("variable.language", SyntaxKind.Keyword),
        new("entity.name.tag", SyntaxKind.Keyword),
        new("entity.name.section", SyntaxKind.Keyword),
        new("markup.heading", SyntaxKind.Keyword),
        new("entity.name.function", SyntaxKind.Function),
        new("support.function", SyntaxKind.Function),
        new("entity.name.type", SyntaxKind.Type),
        new("entity.name.class", SyntaxKind.Type),
        new("entity.other.inherited-class", SyntaxKind.Type),
        new("support.type", SyntaxKind.Type),
        new("support.class", SyntaxKind.Type),
    ];

    /// <summary>The kind of a token.</summary>
    /// <param name="scopes">Its scopes, the outermost (the language) first.</param>
    /// <param name="token">Its text, which tells a word operator (<c>new</c>, <c>and</c>) from a symbol.</param>
    public static SyntaxKind KindOf(IReadOnlyList<string> scopes, ReadOnlySpan<char> token)
    {
        foreach (var scope in scopes)
        {
            if (Is(scope, "comment") || Is(scope, "punctuation.definition.comment"))
            {
                return SyntaxKind.Comment;
            }
        }

        // From the innermost scope out; the first is the language itself.
        for (var index = scopes.Count - 1; index > 0; index--)
        {
            var scope = scopes[index];
            if (IsAny(scope, Embedded))
            {
                break;
            }

            if (Is(scope, "keyword.operator"))
            {
                return token.Length > 0 && char.IsLetter(token[0]) ? SyntaxKind.Keyword : SyntaxKind.Text;
            }

            if (IsAny(scope, TypeNames))
            {
                return SyntaxKind.Type;
            }

            foreach (var entry in Kinds)
            {
                if (Is(scope, entry.Prefix))
                {
                    return entry.Kind;
                }
            }
        }

        return SyntaxKind.Text;
    }

    private static bool IsAny(string scope, string[] prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (Is(scope, prefix))
            {
                return true;
            }
        }

        return false;
    }

    // The scope is the prefix or lies below it: "string" matches "string.quoted", not "stringly".
    private static bool Is(string scope, string prefix) =>
        scope.StartsWith(prefix, StringComparison.Ordinal)
        && (scope.Length == prefix.Length || scope[prefix.Length] == ScopeSeparator);

    private readonly record struct ScopeKind(string Prefix, SyntaxKind Kind);
}
