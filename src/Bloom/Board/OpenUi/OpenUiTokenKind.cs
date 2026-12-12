namespace Bloom.Board.OpenUi;

/// Token kinds of OpenUI Lang (spec/language.md, section 1.3).
internal enum OpenUiTokenKind
{
    Newline,
    LParen,
    RParen,
    LBracket,
    RBracket,
    LBrace,
    RBrace,
    Comma,
    Colon,
    Equals,
    True,
    False,
    Null,
    End,
    String,
    Number,

    /// A name starting with a lowercase letter or `_`.
    Identifier,

    /// A name starting with an uppercase letter.
    TypeName,

    /// `$name` (the token's text keeps the `$`).
    StateName,
    Dot,
    Plus,
    Minus,
    Star,
    Slash,
    Percent,
    EqualEqual,
    NotEqual,
    Greater,
    Less,
    GreaterEqual,
    LessEqual,
    And,
    Or,
    Not,
    Question,

    /// `@Name` (the token's text drops the `@`).
    AtName,
}
