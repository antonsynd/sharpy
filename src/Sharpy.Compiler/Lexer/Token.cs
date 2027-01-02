using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Lexer;

/// <summary>
/// Represents the type of a token in Sharpy source code
/// </summary>
public enum TokenType
{
    // Literals
    Integer,
    Float,
    String,
    RawString,      // r-string (raw string)
    ByteString,     // b-string (byte string literal)
    FStringStart,   // f" or f' - start of f-string
    FStringText,    // literal text segment in f-string
    FStringExprStart, // { - start of interpolated expression in f-string
    FStringExprEnd,   // } - end of interpolated expression in f-string
    FStringFormatSpec, // format specification after : in f-string expression (e.g., ".2f", ">10")
    FStringConversion, // conversion flag after ! in f-string expression (r/s/a, e.g. {x!r})
    FStringSelfDoc,    // '=' self-documenting specifier capturing verbatim source (e.g. {x=})
    FStringEnd,     // " or ' - end of f-string
    True,
    False,
    None,

    // Identifiers and Keywords (v0.1)
    Identifier,

    // Keywords - Control Flow
    Def,
    Class,
    Struct,
    Interface,
    Enum,
    Union,
    If,
    Else,
    Elif,
    While,
    For,
    In,
    Return,
    Break,
    Continue,
    Pass,
    Try,
    Except,
    Finally,
    Raise,
    Assert,
    With,

    // Keywords - Import
    Import,
    From,
    As,

    // Keywords - Type/Value
    Auto,           // Type inference
    Const,
    // `let`, `var` — a fresh block-scoped binding (#1974). They must stay OUTSIDE the Assign…AtAssign
    // range below: the parser classifies assignment operators by the ordinal comparison
    // `Current.Type >= TokenType.Assign && Current.Type <= TokenType.AtAssign`.
    Let,
    Var,
    Lambda,
    Type,           // Type alias declaration

    // Keywords - Pattern Matching
    Match,
    Case,

    // Keywords - Async
    Async,
    Await,
    Yield,

    // Keywords - Members
    Property,
    Event,

    // Keywords - Other
    Delegate,       // Delegate type declaration
    Del,            // Delete statement
    Maybe,          // Optional from nullable expressions
    Super,          // Super class access
    SelfType,       // Self type for method return annotations

    // Future Keywords (reserved)
    Defer,
    Do,

    // Rejected Keywords (Python keywords not supported in Sharpy)
    Global,
    Nonlocal,

    // Boolean operators (keywords)
    And,
    Or,
    Not,
    Is,

    // Operators - Arithmetic
    Plus,           // +
    Minus,          // -
    Star,           // *
    Slash,          // /
    DoubleSlash,    // //
    Percent,        // %
    DoubleStar,     // **

    // Operators - Comparison
    Equal,          // ==
    NotEqual,       // !=
    Bang,           // ! (standalone, for T !E result type syntax)
    Less,           // <
    Greater,        // >
    LessEqual,      // <=
    GreaterEqual,   // >=

    // Operators - Bitwise
    Ampersand,      // &
    Pipe,           // |
    Caret,          // ^
    Tilde,          // ~
    LeftShift,      // <<
    RightShift,     // >>

    // Operators - Assignment
    Assign,         // =
    ColonAssign,    // := (walrus operator)
    PlusAssign,     // +=
    MinusAssign,    // -=
    StarAssign,     // *=
    SlashAssign,    // /=
    DoubleSlashAssign, // //=
    PercentAssign,  // %=
    DoubleStarAssign,  // **=
    AmpersandAssign,   // &=
    PipeAssign,        // |=
    CaretAssign,       // ^=
    LeftShiftAssign,   // <<=
    RightShiftAssign,  // >>=
    NullCoalesceAssign, // ??=
    AtAssign,          // @= (in-place matrix multiplication)

    // Operators - Special
    Question,          // ?
    NullConditional,   // ?.
    Ellipsis,          // ...
    PipeForward,       // |>

    // Delimiters
    LeftParen,      // (
    RightParen,     // )
    LeftBracket,    // [
    RightBracket,   // ]
    LeftBrace,      // {
    RightBrace,     // }
    Comma,          // ,
    Colon,          // :
    Semicolon,      // ;
    Dot,            // .
    Arrow,          // ->
    FatArrow,       // => (late-bound default, PEP 671)
    At,             // @ (decorators)
    Backslash,      // \ (line continuation)

    // Special
    Newline,
    Indent,
    Dedent,
    Eof,
    Backtick,       // ` (for literal names)

    // Comment (usually skipped but useful for documentation tools)
    Comment,
}

/// <summary>
/// Kinds of trivia that can be attached to tokens.
/// </summary>
public enum TriviaKind
{
    Comment,
    BlankLines
}

/// <summary>
/// Represents trivia (non-significant syntax) attached to a token.
/// </summary>
public record Trivia
{
    public TriviaKind Kind { get; init; }
    public string Text { get; init; } = "";
    public int Line { get; init; }
    public int Column { get; init; }
    public int Position { get; init; }
    public int BlankLineCount { get; init; }

    /// <summary>
    /// True for a comment that ends a line carrying code (<c>x = 1  # c</c>) — set when the lexer
    /// reclassifies it as the trailing trivia of that line's last code token. False for a comment on
    /// its own line and for blank lines. The formatter's trivia cursor appends an inline comment to
    /// its anchor's line and writes the others as full lines (P22b, #2077).
    /// </summary>
    public bool IsInline { get; init; }
}

/// <summary>
/// Represents a token in the Sharpy source code
/// </summary>
public record Token : ILocatable
{
    public TokenType Type { get; init; }
    public string Value { get; init; } = string.Empty;
    public int Line { get; init; }
    public int Column { get; init; }

    int? ILocatable.StartLine => Line > 0 ? Line : null;
    int? ILocatable.StartColumn => Line > 0 ? Column : null;

    /// <summary>
    /// The zero-based character offset where this token starts in the source text.
    /// This is -1 if position tracking was not enabled during lexing.
    /// </summary>
    public int Position { get; init; } = -1;

    /// <summary>
    /// Trivia (comments) appearing before this token.
    /// Null when trivia preservation is not enabled.
    /// </summary>
    public IReadOnlyList<Trivia>? LeadingTrivia { get; init; }

    /// <summary>
    /// Trivia (end-of-line comments) appearing after this token on the same line.
    /// Null when trivia preservation is not enabled.
    /// </summary>
    public IReadOnlyList<Trivia>? TrailingTrivia { get; init; }

    /// <summary>
    /// True when this identifier token was produced from a backtick-delimited
    /// literal name (e.g., <c>`class`</c>). Default is false.
    /// </summary>
    public bool IsBacktickEscaped { get; init; }

    /// <summary>
    /// The actual length of this token in the source text, including delimiters
    /// (e.g., quotes for string literals, 'r' prefix for raw strings).
    /// When set, this is used instead of Value.Length for span calculations.
    /// </summary>
    public int? SourceLength { get; init; }

    /// <summary>
    /// Set only on a replacement field's top-level terminator tokens —
    /// <see cref="TokenType.FStringSelfDoc"/>, <see cref="TokenType.FStringConversion"/>, the first
    /// <see cref="TokenType.FStringFormatSpec"/> and <see cref="TokenType.FStringExprEnd"/>: the
    /// hole's verbatim source text from just after <c>{</c> to that token, leading whitespace kept
    /// and trailing whitespace stripped (PEP 750 <c>Interpolation.expression</c>, #1991). The parser
    /// reads it from the terminator right after the expression. It is not part of
    /// <see cref="Value"/> (those tokens' values are load-bearing) and never affects the span.
    /// </summary>
    public string? FStringExpressionText { get; init; }

    /// <summary>
    /// Rides the same terminator token as <see cref="FStringExpressionText"/>: the hole's RAW source
    /// from just after <c>{</c> to the conversion <c>!</c>, the spec <c>:</c> or the closing <c>}</c>
    /// — untrimmed, and for the <c>=</c> form running through the <c>=</c> and its trailing whitespace
    /// (the raw form of the self-documenting text). The unparser writes it verbatim so formatting never
    /// re-spells a replacement field (#2024). Never part of <see cref="Value"/> or the span.
    /// </summary>
    public string? FStringRawText { get; init; }

    /// <summary>
    /// The length of this token in characters.
    /// Returns SourceLength when available (for tokens where Value differs from
    /// source representation, like string literals), otherwise Value.Length.
    /// </summary>
    public int Length => SourceLength ?? Value.Length;

    public Token(TokenType type, string value, int line, int column)
    {
        Type = type;
        Value = value;
        Line = line;
        Column = column;
    }

    public Token(TokenType type, string value, int line, int column, int position)
    {
        Type = type;
        Value = value;
        Line = line;
        Column = column;
        Position = position;
    }

    /// <summary>
    /// Gets a TextSpan representing this token's location in the source.
    /// Returns null if position tracking was not enabled.
    /// </summary>
    public TextSpan? GetSpan()
    {
        if (Position < 0)
            return null;
        return new TextSpan(Position, Length);
    }

    /// <summary>
    /// The span of this token in the source text (ILocatable implementation).
    /// Returns null if position tracking was not enabled.
    /// </summary>
    TextSpan? ILocatable.Span => GetSpan();
}
