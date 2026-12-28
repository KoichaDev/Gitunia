namespace Gitunia.Core.Diff;

/// <summary>What a stretch of code is, as far as its colour goes.</summary>
public enum SyntaxKind : byte
{
    /// <summary>Not code: line numbers, markers, headers.</summary>
    None,

    /// <summary>Code without a colour of its own: names, operators, punctuation.</summary>
    Text,
    Keyword,
    StringLiteral,
    Comment,

    /// <summary>A number or a constant of the language (<c>true</c>, <c>null</c>).</summary>
    Number,
    Type,
    Function,
}
