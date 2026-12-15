using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Lexer;

/// <summary>
/// The mechanisms by which a lex loses track of a literal that can span lines (<see cref="Lexer.LiteralLoss"/>,
/// #2271). Any flag makes <see cref="Lexer.LiteralStateUnknown"/> true.
/// </summary>
[Flags]
public enum LiteralLoss
{
    /// <summary>The token stream's map of string lines is exact.</summary>
    None = 0,

    /// <summary>The lexer aborted inside the read of a literal that can span lines.</summary>
    AbortInsideLiteral = 1,

    /// <summary>Error recovery dropped text holding a literal that can span lines (its opener is never read).</summary>
    DroppedOpener = 2,

    /// <summary>
    /// The error budget stopped the lexer with a literal that can span lines left unread. The compiler's lexer
    /// still stops; the editor's indent map lexes without a budget and never sees this flag (R-FP, #2273).
    /// </summary>
    UnreadRemainder = 4,

    /// <summary>A triple-quoted closer re-paired into a short string (a stray delimiter above it).</summary>
    RePairedCloser = 8,
}

/// <summary>
/// Tokenizes Sharpy source code into a stream of tokens.
/// Implements indentation-based syntax with INDENT/DEDENT tokens.
/// </summary>
public partial class Lexer
{
    /// <summary>
    /// Lightweight sentinel exception for unwinding the lexer call stack.
    /// The diagnostic is recorded into DiagnosticBag before this is thrown.
    /// </summary>
    private class LexerAbortException : Exception { }

    /// <summary>
    /// Record a lexer error into diagnostics and return an exception for stack unwinding.
    /// Usage: <c>throw ReportError("msg", line, col, code);</c>
    /// </summary>
    private LexerAbortException ReportError(string message, int line, int column, string code)
    {
        // Every abort passes through here, so this is the one place that can tell whether recovery
        // (which resumes on the line after _line as code) is about to lose a literal that spans lines.
        // _line is that line: for an unclosed replacement field whose innermost open bracket is its own
        // '{', ReportUnclosedField has moved it to that brace, so a single-line `f"{x` being typed sets
        // nothing; with a bracket open inside the hole it is where the abort was detected, so a hole
        // that crossed a line break inside `f"{', '.join(` sets it.
        if (_multiLineLiteralReads > 0 || _fstringStack.Any(c => c.IsTriple || c.StartLine < _line))
            LiteralLoss |= LiteralLoss.AbortInsideLiteral;

        // An abort on the line where a literal that spanned lines closed is read where the lexer gives up the
        // rest of that line (NoteUnreadLine, R-FR), not by its code here.

        // Compute a TextSpan from line/column using SourceText if available,
        // otherwise fall back to the current _position with a length of 1.
        TextSpan? span = null;
        if (_sourceText != null)
        {
            var start = _sourceText.GetPosition(line, column);
            span = new TextSpan(start, System.Math.Max(1, _position - start));
        }
        else if (_position >= 0 && _position <= _source.Length)
        {
            // Best-effort: use _position as span start with length 1
            var start = System.Math.Max(0, _position > 0 ? _position - 1 : 0);
            span = new TextSpan(start, 1);
        }

        _diagnostics.AddError(message, span, line, column, code: code, phase: CompilerPhase.Lexer);
        return new LexerAbortException();
    }

    private readonly string _source;
    private readonly SourceText? _sourceText;
    private int _position;
    private int _line = 1;
    private int _column = 1;
    private readonly Stack<int> _indentStack = new();
    private readonly Queue<Token> _pendingTokens = new();
    private bool _atLineStart = true;
    private int _bracketDepth = 0;  // Track if we're inside (), [], or {}
    private int _outermostBracketLine;  // the line where _bracketDepth last went 0 → 1; see BracketLeftOpenAtLine
    private readonly ICompilerLogger _logger;
    private readonly DiagnosticBag _diagnostics = new();
    private readonly CancellationToken _cancellationToken;
    private readonly bool _preserveTrivia;
    private List<Trivia>? _pendingTrivia;
    private int _pendingBlankLineCount;
    private int? _resumeAfterUnclosedField;  // see ReportUnclosedField
    private int _multiLineLiteralReads;      // see MultiLineLiteralRead
    private int _tokenStart;                 // start of the token NextToken's main loop is reading; see NoteDroppedSpan
    private readonly List<int> _recoveryResumes = new();     // see RecoveryResumes
    private bool _tokenOnLogicalLine;        // a token was read since the last Newline or recovery; see RecoveryResumesAfterAPossibleHeader
    private bool _colonOnLogicalLine;        // ... and one was a ':' at bracket depth 0 outside any f-string

    /// <summary>
    /// The source offsets where error recovery resumed, ascending: the start of the line after the text
    /// <see cref="RecoverFromError"/> skipped. No token marks the point — recovery consumes the dropped line's
    /// break without a <c>Newline</c> — so a token consumer that resets per-line state at a <c>Newline</c> reads
    /// the line after an error as a continuation of the dropped one: an f-string abandoned by recovery pairs
    /// with the next f-string's end (<see cref="LiteralSpans.Of"/>), and the indent map's next line starts no
    /// logical line (P22g). Recording it changes no token, span, trivia or diagnostic.
    /// </summary>
    internal IReadOnlyList<int> RecoveryResumes => _recoveryResumes;

    private readonly HashSet<int> _recoveryResumesAfterAContinuedLine = new();

    /// <summary>
    /// The <see cref="RecoveryResumes"/> whose dropped line continues on the next: a bracket was still open when the
    /// lexer gave up (<c>x = foo($,</c>) or the dropped text ends in a backslash (<c>y = 1 + $ \</c>). The line after
    /// such a recovery is the user's continuation line, not a statement, even though recovery resets the brackets —
    /// the indent map keeps it out of the lines whose block depth the indent-only check judges (P22g; the verify
    /// round's lost repair). A bracket inside an f-string's replacement field is not one: the depth is the one
    /// <see cref="BracketLeftOpenAtLine"/> reads, the fields' brackets taken off (<see cref="GivenUpLineEnd"/>, lead
    /// ruling L10), so <c>x = f"{foo($)}"</c> does not continue and <c>print(f"{foo($)}"</c> does.
    /// </summary>
    internal IReadOnlySet<int> RecoveryResumesAfterAContinuedLine => _recoveryResumesAfterAContinuedLine;

    private readonly HashSet<int> _recoveryResumesAfterAPossibleHeader = new();

    /// <summary>
    /// The <see cref="RecoveryResumes"/> whose dropped line COULD open a block (P22h, lead ruling L8, #2279): the line,
    /// read as the lexer reads it — the tokens of its logical line read before the abort, plus the text the lexer gave up
    /// with strings, comments and backtick names opaque (<see cref="DroppedLineContinues"/>'s walk) — holds a <c>:</c> at
    /// bracket depth 0, outside any f-string (<c>if foo($):</c>, <c>if x: $</c>, <c>while $:</c>,
    /// <c>def m(self, $):</c>, <c>lambda x: $</c>; and conservatively an annotation, <c>x: int = $</c>). A colon in a
    /// bracket, a string, a comment or a field is not one (<c>d = {a: $}</c>, <c>a[1:$]</c>, <c>s = "a:" + $</c>,
    /// <c>x = $  # a: b</c>), and neither is <c>:=</c>. A line whose END the lexer cannot read — it lies inside an
    /// unterminated short string or backtick name, or an unclosed f-string field (<c>if x == "abc:</c>,
    /// <c>for c in "abc:</c>, <c>if f"{x == y:</c>, <c>if `a:</c>) — is one too (lead ruling L11): the lexer cannot rule
    /// out a colon it never read, the same conservative reading as a bracket "closed" inside an unterminated string
    /// counting as open (<see cref="BracketLeftOpenAtLine"/>). The cost: an unterminated string on a line that opens no
    /// block (<c>x = "abc</c>) is one as well, and the line below it loses its repair. A CLOSED string or backtick name
    /// is read, and its colon is text (<c>s = "a:$"</c>, <c>`a:b`</c>), as is a comment's, even one holding a quote
    /// (<c>x = $  # a: "b</c>). A subset of the resumes NOT in
    /// <see cref="RecoveryResumesAfterAContinuedLine"/>: when the line continues (a bracket or a backslash open at its
    /// end) the next line is its continuation, not a body. A dropped line from which no token was read — an indentation
    /// error (SPY0011–SPY0014) drops the whole line before reading it — is never one. The editor's indent map leaves a
    /// recovery line deeper than such a dropped line alone: the dropped line may be the header of the block it sits in,
    /// and no fact says how deep that block is. Recording it changes no token, span, trivia or diagnostic.
    /// </summary>
    internal IReadOnlySet<int> RecoveryResumesAfterAPossibleHeader => _recoveryResumesAfterAPossibleHeader;

    /// <summary>
    /// The 1-based line of the OPENER of the outermost bracket the lexer left open — a bracket it never saw closed —
    /// or null (P22h, R-FU, #2279). Recorded at the FIRST of two events, which is also the least line (a later
    /// bracket opens later, and recovery resets the depth):
    /// <list type="bullet">
    /// <item>the end of the source with a bracket open (<c>xs = [1,</c> and nothing closes it: every later line is
    /// the bracket's continuation to the lexer) — at <see cref="NextToken"/>'s end-of-source arm, or where an abort
    /// on the last line stops <see cref="TokenizeAll"/> at the end of the source, judged there as at a recovery;</item>
    /// <item>a recovery whose dropped line has a bracket open at its END (<see cref="DroppedLineContinues"/>'s
    /// bracket arm): opened before the abort (<c>x = foo($,</c>; on an earlier line, <c>x = foo(1,</c> then
    /// <c>$, 2</c> → the earlier line), or opened in the text the lexer gave up (<c>x = $ foo(1,</c> → the dropped
    /// line). A dropped line that ends in a backslash continues (<see cref="RecoveryResumesAfterAContinuedLine"/>)
    /// but leaves no bracket open, and a bracket the given-up text closes (<c>if foo($):</c>) is not open.</item>
    /// </list>
    /// A bracket "closed" inside an unterminated short string or backtick name (<c>if foo("abc):</c>,
    /// <c>if foo(`x):</c>) is OPEN to the lexer: the <c>)</c> is string or name text, so the bracket is open at the
    /// line's end to every lexer fact — the user's intent is a parser-level guess R-FU rejected. A bracket left open
    /// INSIDE an f-string's replacement field is not this fact: field brackets are <see cref="NextFStringToken"/>'s,
    /// never <see cref="_bracketDepth"/>, and an unclosed field is <see cref="ReportUnclosedField"/>'s shape
    /// (<see cref="_resumeAfterUnclosedField"/>). The editor's indent map reads it to make no edit below the opener's
    /// line. Recording it changes no token, span, trivia or diagnostic.
    /// </summary>
    internal int? BracketLeftOpenAtLine { get; private set; }

    /// <summary>
    /// Diagnostics collected during lexing. Check HasErrors after TokenizeAll().
    /// </summary>
    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// How the lexer lost track of a literal that can span lines, if it did (<see cref="Lexer.LiteralLoss"/>
    /// flags; <see cref="LiteralLoss.None"/> while the token stream's map of string lines is exact).
    /// Four producers, one consumer contract (<see cref="LiteralStateUnknown"/>):
    /// <list type="bullet">
    /// <item><see cref="LiteralLoss.AbortInsideLiteral"/> — an abort inside the read of such a literal
    /// (<see cref="ReportError"/>).</item>
    /// <item><see cref="LiteralLoss.DroppedOpener"/> — error recovery dropped text that holds one
    /// (an opener line skipped at an indentation error, or the rest of a line after a mid-line abort).</item>
    /// <item><see cref="LiteralLoss.UnreadRemainder"/> — the error budget stopped the lexer with one left unread.</item>
    /// <item><see cref="LiteralLoss.RePairedCloser"/> — a triple-quoted closer re-paired into a short
    /// string: it is immediately followed by a quote character, or the lexer gives up the rest of the line
    /// where a literal that spanned lines closed and that text leaves a quote unpaired at the line's end — whatever
    /// the abort's code (<see cref="NoteUnreadLine"/>, R-FR; the aborted literal's own delimiters pair, R-FV).</item>
    /// </list>
    /// Recording a flag changes no token, span, trivia or diagnostic.
    /// </summary>
    public LiteralLoss LiteralLoss { get; private set; }

    /// <summary>
    /// True once the lexer has lost a literal that can span lines (<see cref="LiteralLoss"/> is not
    /// <see cref="LiteralLoss.None"/>): a triple-quoted plain, <c>d</c>, <c>r</c>, <c>dr</c>, <c>b</c>,
    /// <c>f</c>, <c>t</c> or <c>df</c> string, or a single-quoted f-/t-string whose replacement field
    /// crossed a line break. Error recovery resumes on the next line as code, an error budget stop leaves
    /// the rest of the source without tokens, and a re-paired closer turns string content into code, so
    /// the token stream's map of which lines are string content is a guess from that point — and,
    /// because every later delimiter may pair the other way round, for the whole document. A
    /// single-quoted literal that ends at its line sets nothing. It changes no token or diagnostic. (The editor's
    /// indent map lexes without a budget — <c>IndentationService.StructureLexer</c>, R-FP — so a budget stop is
    /// never what it reads.)
    /// </summary>
    public bool LiteralStateUnknown => LiteralLoss != LiteralLoss.None;

    /// <summary>
    /// The scope of a triple-quoted plain/raw/byte read: while one is open, an abort through
    /// <see cref="ReportError"/> sets <see cref="LiteralLoss.AbortInsideLiteral"/>. Entered by each
    /// triple-quoted arm with <c>using var _ = new MultiLineLiteralRead(this);</c>.
    /// </summary>
    private readonly ref struct MultiLineLiteralRead
    {
        private readonly Lexer _lexer;

        public MultiLineLiteralRead(Lexer lexer)
        {
            _lexer = lexer;
            _lexer._multiLineLiteralReads++;
        }

        public void Dispose() => _lexer._multiLineLiteralReads--;
    }

    /// <summary>
    /// The SourceText being lexed, if one was provided.
    /// Available for downstream pipeline stages that need structured source access.
    /// </summary>
    public SourceText? SourceText => _sourceText;

    // F-string state tracking
    private readonly Stack<FStringContext> _fstringStack = new();

    // Keywords mapping
    private static readonly Dictionary<string, TokenType> Keywords = new()
    {
        // Control flow
        { "def", TokenType.Def },
        { "class", TokenType.Class },
        { "struct", TokenType.Struct },
        { "interface", TokenType.Interface },
        { "enum", TokenType.Enum },
        { "union", TokenType.Union },
        { "if", TokenType.If },
        { "else", TokenType.Else },
        { "elif", TokenType.Elif },
        { "while", TokenType.While },
        { "for", TokenType.For },
        { "in", TokenType.In },
        { "return", TokenType.Return },
        { "break", TokenType.Break },
        { "continue", TokenType.Continue },
        { "pass", TokenType.Pass },
        { "try", TokenType.Try },
        { "except", TokenType.Except },
        { "finally", TokenType.Finally },
        { "raise", TokenType.Raise },
        { "assert", TokenType.Assert },
        { "with", TokenType.With },

        // Import
        { "import", TokenType.Import },
        { "from", TokenType.From },
        { "as", TokenType.As },

        // Type/Value
        { "auto", TokenType.Auto },
        { "const", TokenType.Const },
        { "let", TokenType.Let },
        { "lambda", TokenType.Lambda },
        { "type", TokenType.Type },

        // Pattern Matching
        { "match", TokenType.Match },
        { "case", TokenType.Case },

        // Async
        { "async", TokenType.Async },
        { "await", TokenType.Await },
        { "yield", TokenType.Yield },

        // Members
        { "property", TokenType.Property },
        { "event", TokenType.Event },

        // Other
        { "delegate", TokenType.Delegate },
        { "del", TokenType.Del },
        { "maybe", TokenType.Maybe },
        { "super", TokenType.Super },
        { "Self", TokenType.SelfType },

        // Future Keywords (reserved)
        { "defer", TokenType.Defer },
        { "do", TokenType.Do },

        // N6 declarations (docs/design/name-resolution.md): write an outer binding from a function
        { "global", TokenType.Global },
        { "nonlocal", TokenType.Nonlocal },

        // Boolean values and operators
        { "True", TokenType.True },
        { "False", TokenType.False },
        { "None", TokenType.None },
        { "and", TokenType.And },
        { "or", TokenType.Or },
        { "not", TokenType.Not },
        { "is", TokenType.Is },
    };

    private static readonly IReadOnlySet<string> _keywordNames = new HashSet<string>(Keywords.Keys) { "self" };

    /// <summary>
    /// All Sharpy keyword names, including the contextual keyword "self".
    /// </summary>
    public static IReadOnlySet<string> KeywordNames => _keywordNames;

    public Lexer(string source, ICompilerLogger? logger = null, int startLine = 1, int startColumn = 1,
        CancellationToken cancellationToken = default, bool preserveTrivia = false)
    {
        _source = source;
        _sourceText = null;
        _line = startLine;
        _column = startColumn;
        _indentStack.Push(0);  // Base indentation level
        _logger = logger ?? NullLogger.Instance;
        _cancellationToken = cancellationToken;
        _preserveTrivia = preserveTrivia;
        if (preserveTrivia)
            _pendingTrivia = new List<Trivia>();
        _logger.LogInfo($"Lexer initialized, source length: {source.Length}");

        // If we're starting at a non-default position, we're lexing a fragment (like an f-string expression)
        // In this case, don't measure indentation
        if (startLine != 1 || startColumn != 1)
        {
            _atLineStart = false;
        }
    }

    /// <summary>
    /// Creates a new Lexer from a SourceText, enabling structured source access
    /// for downstream pipeline stages (e.g., LSP, diagnostic rendering).
    /// </summary>
    /// <param name="sourceText">The source text to lex.</param>
    /// <param name="logger">Optional compiler logger.</param>
    public Lexer(SourceText sourceText, ICompilerLogger? logger = null,
        CancellationToken cancellationToken = default, bool preserveTrivia = false)
    {
        _source = sourceText.ToString();
        _sourceText = sourceText;
        _indentStack.Push(0);
        _logger = logger ?? NullLogger.Instance;
        _cancellationToken = cancellationToken;
        _preserveTrivia = preserveTrivia;
        if (preserveTrivia)
            _pendingTrivia = new List<Trivia>();
        _logger.LogInfo($"Lexer initialized from SourceText, source length: {_source.Length}");
    }

    /// <summary>
    /// Maximum number of lexer errors before aborting tokenization.
    /// Default is 25, matching the parser's error budget.
    /// </summary>
    public int MaxErrors { get; set; } = 25;

    /// <summary>
    /// Enabled experimental feature flags. Carried for future lexer/parser-scoped
    /// feature gates (roadmap C2); no lexer feature is gated yet.
    /// </summary>
    public Shared.FeatureFlags Features { get; set; } = Shared.FeatureFlags.None;

    /// <summary>
    /// Tokenize the entire source into a list of tokens.
    /// Lexer errors are collected into Diagnostics instead of propagating.
    /// On error, the lexer attempts to recover by skipping to the next newline
    /// and continuing tokenization. Stops after MaxErrors lexer errors.
    /// </summary>
    public List<Token> TokenizeAll()
    {
        // Presize from source length to avoid the log-n backing-array reallocations as the
        // token list grows. ~1 token per 4 source chars is a conservative estimate for typical
        // Sharpy source; a low estimate only costs the usual doubling, an over-estimate at most
        // one oversized array. Capacity only — the token sequence is unchanged.
        var tokens = new List<Token>(System.Math.Max(16, _source.Length / 4));

        while (true)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // The token is read and kept inside the try, so no statement after it reads a variable the
                // catch path leaves unassigned (Stryker's statement-removal mutant otherwise hits CS0165 and
                // safe mode drops every mutation in this method — P68 Design Decision 8, #2300).
                var token = NextToken();
                tokens.Add(token);

                if (token.Type == TokenType.Eof)
                    break;
            }
            catch (LexerAbortException)
            {
                // Error already recorded in _diagnostics by ReportError()
                var resumesAfterUnclosedField = _resumeAfterUnclosedField != null;
                if (_resumeAfterUnclosedField is { } bracket)
                {
                    // An unclosed replacement field swallowed the rest of the source: drop what was
                    // lexed past its bracket; recovery resumes on the line after it.
                    tokens.RemoveAll(t => t.Position > bracket);
                    _pendingTrivia?.RemoveAll(t => t.Position > bracket);
                    _resumeAfterUnclosedField = null;
                }
                // The text the lexer gives up, read from where it gave the line up (the aborted literal's own
                // start, so that it is skipped as the literal it is; past an unclosed field's own bracket, which
                // is the field's, not a bracket of the line).
                var droppedFrom = UnreadTextStart(fromTheAbortedLiteral: !resumesAfterUnclosedField);
                if (resumesAfterUnclosedField && droppedFrom < _source.Length && _source[droppedFrom] == '{')
                    droppedFrom++;
                if (_diagnostics.ErrorCount >= MaxErrors || _position >= _source.Length)
                {
                    // Neither stop runs recovery, so the rest of this line is given up here: the close-line
                    // rule reads it as NoteDroppedSpan does (one NoteUnreadLine for every hook). Read from the
                    // aborted literal's own start when the abort landed inside one (UnreadTextStart).
                    var unreadFrom = UnreadTextStart(fromTheAbortedLiteral: !resumesAfterUnclosedField);
                    NoteUnreadLine(unreadFrom);
                    // An abort on the last line is the end of the source: a bracket open at that line's END is
                    // left open as at a recovery (BracketLeftOpenAtLine). The budget stop reads no further, so
                    // where the source's brackets end is unknown there.
                    if (_position >= _source.Length)
                        NoteBracketLeftOpen(GivenUpLineEnd(_source.AsSpan(droppedFrom), resumesAfterUnclosedField));
                    if (_diagnostics.ErrorCount >= MaxErrors)
                    {
                        // The rest of the source gets no token: a literal that can span lines in it is
                        // lost even when it is closed (its lines read as dropped code lines).
                        if (_position < _source.Length && HoldsALiteralSpanningLines(_source.AsSpan(unreadFrom)))
                            LiteralLoss |= LiteralLoss.UnreadRemainder;
                        _diagnostics.AddWarning(
                            $"Too many errors ({MaxErrors}); further errors suppressed. Use '--max-errors' to increase the limit.",
                            _line, _column,
                            code: DiagnosticCodes.Infrastructure.TooManyErrors,
                            phase: CompilerPhase.Lexer);
                    }
                    tokens.Add(new Token(TokenType.Eof, "", _line, _column, _position));
                    break;
                }

                NoteDroppedSpan(fromTheAbortedLiteral: !resumesAfterUnclosedField);
                RecoverFromError(droppedFrom, resumesAfterUnclosedField);
                continue;
            }
        }

        if (_preserveTrivia)
            ReclassifyTrailingTrivia(tokens, _source);

        _logger.LogInfo($"Lexing completed ({tokens.Count} tokens produced)");
        return tokens;
    }

    /// <summary>
    /// Post-processes the token list to reclassify inline comments as trailing trivia.
    /// An inline comment (on the same line as preceding code) is moved from
    /// LeadingTrivia of the current token to TrailingTrivia of the last code token
    /// on that line — the line the token ENDS on, so a comment after a multi-line string's
    /// closing quotes trails the string instead of being lost (#2068).
    /// </summary>
    private static void ReclassifyTrailingTrivia(List<Token> tokens, string source)
    {
        int lastCodeTokenIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];

            if (token.LeadingTrivia != null && token.LeadingTrivia.Count > 0 && lastCodeTokenIndex >= 0)
            {
                var prevCodeToken = tokens[lastCodeTokenIndex];
                List<Trivia>? trailing = null;
                List<Trivia>? remaining = null;

                var prevEndLine = EndLine(prevCodeToken, source);
                foreach (var trivia in token.LeadingTrivia)
                {
                    if (trivia.Line == prevEndLine)
                    {
                        trailing ??= new List<Trivia>();
                        trailing.Add(trivia with { IsInline = true });
                    }
                    else
                    {
                        remaining ??= new List<Trivia>();
                        remaining.Add(trivia);
                    }
                }

                if (trailing != null)
                {
                    tokens[lastCodeTokenIndex] = prevCodeToken with { TrailingTrivia = trailing };
                    tokens[i] = token with { LeadingTrivia = remaining };
                }
            }

            if (token.Type is not (TokenType.Newline or TokenType.Indent or TokenType.Dedent or TokenType.Eof))
                lastCodeTokenIndex = i;
        }
    }

    /// <summary>
    /// The line a token's source text ends on: its start line plus the line breaks inside its span
    /// (a triple-quoted string, a multi-line f-string text or replacement-field token).
    /// </summary>
    private static int EndLine(Token token, string source)
    {
        var line = token.Line;
        if (token.Position < 0)
            return line;
        var end = Math.Min(source.Length, token.Position + token.Length);
        for (int i = token.Position; i < end; i++)
        {
            if (source[i] == '\n' || (source[i] == '\r' && (i + 1 >= end || source[i + 1] != '\n')))
                line++;
        }
        return line;
    }

    /// <summary>
    /// Attempt to recover from a lexer error by advancing to the next newline.
    /// Resets indentation and bracket state to avoid cascading errors from
    /// the corrupted line.
    /// </summary>
    private void RecoverFromError(int droppedFrom, bool afterUnclosedField)
    {
        // The dropped line's END state, judged ONCE (lead ruling L10) before the depth and the f-string state are reset
        // below: whether it continues on the next (RecoveryResumesAfterAContinuedLine — a bracket or a trailing
        // backslash), whether a bracket is left open (BracketLeftOpenAtLine; a backslash leaves none), and whether it
        // could open a block (RecoveryResumesAfterAPossibleHeader).
        var lineEnd = GivenUpLineEnd(_source.AsSpan(droppedFrom), afterUnclosedField);
        NoteBracketLeftOpen(lineEnd);
        var continues = lineEnd.BracketOpen || lineEnd.Backslash;
        var possibleHeader = !continues && _tokenOnLogicalLine && (_colonOnLogicalLine || lineEnd.ColonAtDepthZero || lineEnd.EndUnreadable);
        _tokenOnLogicalLine = false;
        _colonOnLogicalLine = false;

        // Skip to the next newline character (\n or \r)
        while (_position < _source.Length && _source[_position] != '\n' && _source[_position] != '\r')
        {
            _position++;
            _column++;
        }

        // Advance past the newline if present (handle \n, \r\n, and bare \r)
        if (_position < _source.Length)
        {
            if (_source[_position] == '\r')
            {
                _position++;
                // Handle \r\n sequence
                if (_position < _source.Length && _source[_position] == '\n')
                {
                    _position++;
                }
            }
            else if (_source[_position] == '\n')
            {
                _position++;
            }
            _line++;
            _column = 1;
        }

        // Reset line-start state so indentation processing restarts cleanly
        _atLineStart = true;

        // Reset indent stack to base level to avoid cascading indent errors
        _indentStack.Clear();
        _indentStack.Push(0);

        // Clear any pending indent/dedent tokens that may be stale
        _pendingTokens.Clear();

        // Reset bracket depth — unmatched brackets from the error line shouldn't persist
        _bracketDepth = 0;

        // Clear f-string state — unterminated f-strings shouldn't affect recovery
        _fstringStack.Clear();

        _recoveryResumes.Add(_position);
        if (continues)
            _recoveryResumesAfterAContinuedLine.Add(_position);
        if (possibleHeader)
            _recoveryResumesAfterAPossibleHeader.Add(_position);
    }

    /// <summary>
    /// The END state of the line the lexer gives up (<paramref name="given"/>, read from <see cref="UnreadTextStart"/>):
    /// the ONE computation behind <see cref="RecoveryResumesAfterAContinuedLine"/>, <see cref="BracketLeftOpenAtLine"/>
    /// and <see cref="RecoveryResumesAfterAPossibleHeader"/> (lead ruling L10 — the continued judgment read the raw
    /// depth while the fact took the fields' brackets off, so <c>x = f"{foo($)}"</c> continued with no bracket left
    /// open, and the line below it was neither frozen nor judged). Called before the depth and the f-string state are
    /// reset. Only brackets OUTSIDE f-string replacement fields count: a field's <c>(</c>/<c>[</c> is read through
    /// <see cref="ReadOperatorOrDelimiter"/>, so <see cref="_bracketDepth"/> holds it too, and the open fields'
    /// <see cref="FStringField.ParenDepth"/> is taken off (a bracket can open inside a field only after every bracket
    /// around the f-string, so the outermost one left is still a real bracket's). After an unclosed replacement field
    /// (<paramref name="afterUnclosedField"/>) the given-up text starts at the field's innermost bracket and is the
    /// field's own expression: only a bracket open AROUND the f-string counts there (<c>print(f"{x</c>), never the
    /// field's (<c>f"{foo(1,</c>), and the field's text ends no line in a backslash and holds no header colon.
    /// </summary>
    private LineEnd GivenUpLineEnd(ReadOnlySpan<char> given, bool afterUnclosedField)
    {
        var depth = _bracketDepth - _fstringStack.Sum(context => context.Fields.Sum(field => field.ParenDepth));
        return afterUnclosedField
            ? new LineEnd(BracketOpen: depth > 0, Backslash: false, OpenedInGivenUpText: false, ColonAtDepthZero: false, EndUnreadable: true)
            : DroppedLineContinues(given, depth);
    }

    /// <summary>
    /// Records <see cref="BracketLeftOpenAtLine"/> (first event wins) when the line the lexer gives up has a bracket
    /// open at its END (<see cref="GivenUpLineEnd"/>): the opener's line is <see cref="_line"/> when the outermost
    /// bracket left open was opened in the given-up text, else <see cref="_outermostBracketLine"/> (opened before the
    /// abort — on this line or an earlier one).
    /// </summary>
    private void NoteBracketLeftOpen(LineEnd lineEnd)
    {
        if (BracketLeftOpenAtLine == null && lineEnd.BracketOpen)
            BracketLeftOpenAtLine = lineEnd.OpenedInGivenUpText ? _line : _outermostBracketLine;
    }

    /// <summary>
    /// Get the next token from the source
    /// </summary>
    public Token NextToken()
    {
        while (true)
        {
            // Return pending tokens first (INDENT/DEDENT)
            if (_pendingTokens.Count > 0)
                return _pendingTokens.Dequeue();

            // If we're inside an f-string, handle f-string content
            if (_fstringStack.Count > 0)
            {
                return NextFStringToken();
            }

            // Handle end of file
            if (_position >= _source.Length)
            {
                // Generate DEDENTs for remaining indentation levels
                if (_indentStack.Count > 1)
                {
                    _indentStack.Pop();
                    return CreateToken(TokenType.Dedent, "", _line, _column, _position);
                }
                if (_preserveTrivia)
                    FlushPendingBlankLines();
                if (_bracketDepth > 0)
                    BracketLeftOpenAtLine ??= _outermostBracketLine;
                return CreateToken(TokenType.Eof, "", _line, _column, _position);
            }

            // Handle indentation at line start
            if (_atLineStart && _bracketDepth == 0)
            {
                var indentToken = HandleLineStartIndentation();
                if (indentToken != null)
                    return indentToken;
                if (_atLineStart)
                    continue;
            }
            else if (_atLineStart && _bracketDepth > 0)
            {
                // Inside brackets, skip indentation but clear the flag so that
                // when bracket depth returns to 0, HandleLineStartIndentation
                // doesn't fire on a subsequent newline (which would swallow
                // the Newline token needed to terminate the enclosing statement).
                _atLineStart = false;
            }

            // Skip whitespace (except newlines)
            SkipWhitespace();

            if (_position >= _source.Length)
                continue;  // Loop to handle EOF

            var startLine = _line;
            var startColumn = _column;
            var startPosition = _position;
            var current = _source[_position];
            _tokenStart = startPosition;

            // Comments — skip and loop (no recursion)
            if (current == '#')
            {
                SkipComment();
                continue;
            }

            // Backslash line continuation
            if (current == '\\')
            {
                var nextPos = _position + 1;

                // If next character doesn't exist
                if (nextPos >= _source.Length)
                {
                    // Backslash at EOF - check if it's the only token
                    if (_position == 0)
                    {
                        // Just a standalone backslash token
                        // Fall through to treat as backslash operator/delimiter
                    }
                    else
                    {
                        // Backslash at EOF after other content - likely a mistake
                        throw ReportError("Backslash at end of file", _line, _column, DiagnosticCodes.Lexer.BackslashAtEof);
                    }
                }
                else
                {
                    // Check for trailing whitespace after backslash
                    var tempPos = nextPos;
                    while (tempPos < _source.Length && (_source[tempPos] == ' ' || _source[tempPos] == '\t'))
                        tempPos++;

                    // After skipping whitespace, check if we have a newline
                    if (tempPos < _source.Length && (_source[tempPos] == '\n' || _source[tempPos] == '\r'))
                    {
                        if (tempPos != nextPos)
                        {
                            // There was whitespace between \ and newline
                            throw ReportError("Backslash line continuation cannot have trailing whitespace", _line, _column, DiagnosticCodes.Lexer.BackslashTrailingWhitespace);
                        }

                        // Valid line continuation - skip the backslash and newline
                        _position = tempPos;
                        if (_source[_position] == '\r' && _position + 1 < _source.Length && _source[_position + 1] == '\n')
                            _position += 2;
                        else
                            _position++;

                        _line++;
                        _column = 1;
                        continue;  // Loop to get next token
                    }
                    else if (tempPos >= _source.Length && tempPos != nextPos)
                    {
                        // Backslash followed by whitespace at end of file
                        throw ReportError("Backslash at end of file", _line, _column, DiagnosticCodes.Lexer.BackslashAtEof);
                    }
                    // Otherwise, fall through to treat backslash as operator
                }
            }

            // Newlines
            if (current == '\n' || current == '\r')
            {
                if (_bracketDepth > 0)
                {
                    // Inside brackets, skip newlines
                    if (current == '\r')
                    {
                        _position++;
                        _column++;
                        // Check for \r\n sequence
                        if (_position < _source.Length && _source[_position] == '\n')
                        {
                            _position++;
                        }
                    }
                    else
                    {
                        _position++;
                    }
                    _line++;
                    _column = 1;
                    _atLineStart = true;
                    continue;  // Loop to get next token
                }

                // Normal newline token
                if (current == '\r')
                {
                    _position++;
                    _column++;
                    // Check for \r\n sequence
                    if (_position < _source.Length && _source[_position] == '\n')
                    {
                        _position++;
                    }
                }
                else
                {
                    _position++;
                }
                _line++;
                _column = 1;
                _atLineStart = true;
                return LogAndReturn(CreateToken(TokenType.Newline, "\n", startLine, startColumn, startPosition));
            }

            // String literals of every prefix (f/t-strings enter f-string mode)
            if (TryReadStringLiteralStart(out var literal))
                return LogAndReturn(literal);

            // Backtick-delimited literal names, numbers, identifiers and keywords
            if (TryReadWordToken(out var word))
                return LogAndReturn(word);

            // Operators and delimiters
            return LogAndReturn(ReadOperatorOrDelimiter());
        } // while (true)
    }

    /// <summary>
    /// The string-literal prefix table (#2010), longest prefix first so <c>dr</c>/<c>df</c> win over
    /// <c>d</c>: bare quotes, <c>f</c>, <c>t</c> (PEP 750), <c>r</c>, <c>b</c>, <c>d</c>/<c>dr</c>/<c>df</c>
    /// (PEP 822). <c>rf</c>/<c>fr</c> and uppercase prefixes are unsupported everywhere (#2045).
    /// </summary>
    private static readonly ImmutableArray<(string Prefix, Func<Lexer, Token> Read)> StringLiteralStarts =
        ImmutableArray.Create<(string, Func<Lexer, Token>)>(
            ("dr", lexer => lexer.ReadDedentedRawString()),
            ("df", lexer => lexer.ReadDedentedFStringStart()),
            ("f", lexer => lexer.ReadFStringStart()),
            ("t", lexer => lexer.ReadTStringStart()),
            ("r", lexer => lexer.ReadRawString()),
            ("b", lexer => lexer.ReadByteString()),
            ("d", lexer => lexer.ReadDedentedString()),
            ("", lexer => lexer.ReadString()));

    /// <summary>The prefixes <see cref="TryReadStringLiteralStart"/> recognises (for the hole × prefix matrix).</summary>
    internal static IEnumerable<string> StringLiteralPrefixes => StringLiteralStarts.Select(s => s.Prefix);

    /// <summary>
    /// The ONE string-literal prefix dispatch (#2010), shared by the main loop and the replacement-field
    /// tokenizer: at a quote, or at a known prefix immediately followed by a quote, reads the literal
    /// (a nested f-/t-string enters f-string mode) and returns true.
    /// </summary>
    private bool TryReadStringLiteralStart([NotNullWhen(true)] out Token? token)
    {
        foreach (var (prefix, read) in StringLiteralStarts)
        {
            if (IsStringLiteralStart(prefix))
            {
                token = read(this);
                return true;
            }
        }

        token = null;
        return false;
    }

    /// <summary>The position of the opening quote when a string literal of a known prefix starts here, else -1.</summary>
    private int StringLiteralQuoteAt()
    {
        foreach (var (prefix, _) in StringLiteralStarts)
        {
            if (IsStringLiteralStart(prefix))
                return _position + prefix.Length;
        }
        return -1;
    }

    private bool IsStringLiteralStart(string prefix) => IsStringLiteralStartAt(prefix, _position);

    private bool IsStringLiteralStartAt(string prefix, int at)
    {
        var quoteAt = at + prefix.Length;
        return quoteAt < _source.Length && (_source[quoteAt] == '"' || _source[quoteAt] == '\'')
            && string.CompareOrdinal(_source, at, prefix, 0, prefix.Length) == 0;
    }

    /// <summary>
    /// The ONE name/number dispatch, shared by the main loop and the replacement-field tokenizer (the
    /// hole grammar is the main loop's, P22): a backtick-delimited literal name, a number, or an
    /// identifier/keyword. Returns false (consuming nothing) at any other character.
    /// </summary>
    private bool TryReadWordToken([NotNullWhen(true)] out Token? token)
    {
        var current = _source[_position];
        token = current == '`' ? ReadLiteralName()
            : char.IsDigit(current) ? ReadNumber()
            : char.IsLetter(current) || current == '_' ? ReadIdentifierOrKeyword()
            : null;
        return token != null;
    }

    private Token LogAndReturn(Token token)
    {
        _logger.LogTokenRead(token.Type.ToString(), token.Line, token.Column, token.Value);
        return token;
    }

    /// <summary>
    /// Creates a token with position tracking.
    /// When trivia preservation is enabled, attaches any pending trivia as leading trivia.
    /// </summary>
    private Token CreateToken(TokenType type, string value, int startLine, int startColumn, int startPosition,
        int? sourceLength = null, string? fstringExpressionText = null, string? fstringRawText = null)
    {
        var token = new Token(type, value, startLine, startColumn, startPosition);

        // RecoveryResumesAfterAPossibleHeader: what the logical line read so far holds (a Newline ends it)
        if (type == TokenType.Newline)
        {
            _tokenOnLogicalLine = false;
            _colonOnLogicalLine = false;
        }
        else if (type is not (TokenType.Indent or TokenType.Dedent or TokenType.Eof))
        {
            _tokenOnLogicalLine = true;
            if (type == TokenType.Colon && _bracketDepth == 0 && _fstringStack.Count == 0)
                _colonOnLogicalLine = true;
        }

        if (sourceLength.HasValue)
            token = token with { SourceLength = sourceLength };

        if (fstringExpressionText != null)
            token = token with { FStringExpressionText = fstringExpressionText };

        if (fstringRawText != null)
            token = token with { FStringRawText = fstringRawText };

        if (_preserveTrivia && _pendingTrivia!.Count > 0
            && type is not (TokenType.Indent or TokenType.Dedent))
        {
            token = token with { LeadingTrivia = _pendingTrivia.ToList() };
            _pendingTrivia.Clear();
        }

        return token;
    }

    private void FlushPendingBlankLines()
    {
        if (_pendingBlankLineCount > 0)
        {
            _pendingTrivia!.Add(new Trivia
            {
                Kind = TriviaKind.BlankLines,
                BlankLineCount = _pendingBlankLineCount,
                Line = _line,
                Column = 1,
                Position = _position
            });
            _pendingBlankLineCount = 0;
        }
    }

    private void SkipWhitespace()
    {
        while (_position < _source.Length)
        {
            var c = _source[_position];
            if (c == ' ' || c == '\t')
            {
                _position++;
                _column++;
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    /// At a <c>\n</c> or <c>\r</c>: consumes one source line break — <c>\r\n</c>, <c>\n</c> or a bare
    /// <c>\r</c>, as the main loop counts lines — and advances the line. Every string-content arm reads a
    /// line break through here and appends <c>\n</c>: python reads source with universal newlines, so a
    /// CRLF file's <c>"""a\r\nb"""</c> is <c>'a\nb'</c> in every prefix kind.
    /// </summary>
    private void ConsumeLineBreak()
    {
        if (_source[_position] == '\r' && _position + 1 < _source.Length && _source[_position + 1] == '\n')
            _position += 2;
        else
            _position++;
        _line++;
        _column = 1;
    }

    /// <summary>
    /// Source text copied out verbatim (a replacement field's expression, <c>=</c> and raw texts) as
    /// python sees it: every <c>\r\n</c> and bare <c>\r</c> read as <c>\n</c>.
    /// </summary>
    private static string WithUniversalNewlines(string text) =>
        text.Contains('\r', StringComparison.Ordinal) ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : text;

    private char Peek(int offset = 1)
    {
        var pos = _position + offset;
        return pos < _source.Length ? _source[pos] : '\0';
    }

    private void SkipComment()
    {
        var startLine = _line;
        var startColumn = _column;
        var startPosition = _position;
        var sb = new StringBuilder();

        // Skip the '#'
        _position++;
        _column++;

        while (_position < _source.Length && _source[_position] != '\n' && _source[_position] != '\r')
        {
            sb.Append(_source[_position]);
            _position++;
            _column++;
        }

        if (_preserveTrivia)
        {
            _pendingTrivia!.Add(new Trivia
            {
                Kind = TriviaKind.Comment,
                Text = "#" + sb.ToString(),
                Line = startLine,
                Column = startColumn,
                Position = startPosition
            });
        }
    }

    private Token ReadIdentifierOrKeyword()
    {
        var startLine = _line;
        var startColumn = _column;
        var startPosition = _position;
        var sb = new StringBuilder();

        while (_position < _source.Length &&
               (char.IsLetterOrDigit(_source[_position]) || _source[_position] == '_'))
        {
            sb.Append(_source[_position]);
            _position++;
            _column++;
        }

        var value = sb.ToString();

        // Check if it's a keyword
        if (Keywords.TryGetValue(value, out var tokenType))
            return CreateToken(tokenType, value, startLine, startColumn, startPosition);

        return CreateToken(TokenType.Identifier, value, startLine, startColumn, startPosition);
    }

    private Token ReadLiteralName()
    {
        var startLine = _line;
        var startColumn = _column;
        var startPosition = _position;
        var sb = new StringBuilder();

        // Skip opening backtick
        _position++;
        _column++;

        while (_position < _source.Length)
        {
            var c = _source[_position];

            if (c == '`')
            {
                // Found closing backtick. The token's source extent must include both
                // backticks (value stays bare) — LSP ranges and rename edit lengths are
                // computed from the span, and Name.Length is 2 short for `name` (#1281).
                _position++;
                _column++;
                return CreateToken(TokenType.Identifier, sb.ToString(), startLine, startColumn, startPosition,
                    sourceLength: _position - startPosition)
                    with
                { IsBacktickEscaped = true };
            }

            if (c == '\n' || c == '\r')
            {
                throw ReportError("Unterminated literal name (backtick-delimited identifier)", _line, _column, DiagnosticCodes.Lexer.UnterminatedBacktickIdentifier);
            }

            // Dots are allowed inside backtick-delimited identifiers (#713), enabling
            // natural .NET interop like `System.Collections.Generic`.

            sb.Append(c);
            _position++;
            _column++;
        }

        throw ReportError("Unterminated literal name (backtick-delimited identifier)", _line, _column, DiagnosticCodes.Lexer.UnterminatedBacktickIdentifier);
    }

    private Token ReadOperatorOrDelimiter()
    {
        var startLine = _line;
        var startColumn = _column;
        var startPosition = _position;
        var c = _source[_position];

        // Two-character and three-character operators
        if (_position + 2 < _source.Length)
        {
            var threeChar = _source.Substring(_position, 3);
            switch (threeChar)
            {
                case "...":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.Ellipsis, threeChar, startLine, startColumn, startPosition);
                case "<<=":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.LeftShiftAssign, threeChar, startLine, startColumn, startPosition);
                case ">>=":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.RightShiftAssign, threeChar, startLine, startColumn, startPosition);
                case "**=":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.DoubleStarAssign, threeChar, startLine, startColumn, startPosition);
                case "//=":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.DoubleSlashAssign, threeChar, startLine, startColumn, startPosition);
                case "??=":
                    _position += 3;
                    _column += 3;
                    return CreateToken(TokenType.NullCoalesceAssign, threeChar, startLine, startColumn, startPosition);
            }
        }

        if (_position + 1 < _source.Length)
        {
            var twoChar = _source.Substring(_position, 2);
            switch (twoChar)
            {
                case "==":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.Equal, twoChar, startLine, startColumn, startPosition);
                case "!=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.NotEqual, twoChar, startLine, startColumn, startPosition);
                case "<=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.LessEqual, twoChar, startLine, startColumn, startPosition);
                case ">=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.GreaterEqual, twoChar, startLine, startColumn, startPosition);
                case "<<":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.LeftShift, twoChar, startLine, startColumn, startPosition);
                case ">>":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.RightShift, twoChar, startLine, startColumn, startPosition);
                case "**":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.DoubleStar, twoChar, startLine, startColumn, startPosition);
                case "//":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.DoubleSlash, twoChar, startLine, startColumn, startPosition);
                case "->":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.Arrow, twoChar, startLine, startColumn, startPosition);
                case "=>":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.FatArrow, twoChar, startLine, startColumn, startPosition);
                case "?.":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.NullConditional, twoChar, startLine, startColumn, startPosition);
                case "+=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.PlusAssign, twoChar, startLine, startColumn, startPosition);
                case "-=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.MinusAssign, twoChar, startLine, startColumn, startPosition);
                case "*=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.StarAssign, twoChar, startLine, startColumn, startPosition);
                case "/=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.SlashAssign, twoChar, startLine, startColumn, startPosition);
                case "%=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.PercentAssign, twoChar, startLine, startColumn, startPosition);
                case "&=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.AmpersandAssign, twoChar, startLine, startColumn, startPosition);
                case "|=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.PipeAssign, twoChar, startLine, startColumn, startPosition);
                case "|>":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.PipeForward, twoChar, startLine, startColumn, startPosition);
                case "^=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.CaretAssign, twoChar, startLine, startColumn, startPosition);
                case "@=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.AtAssign, twoChar, startLine, startColumn, startPosition);
                case ":=":
                    _position += 2;
                    _column += 2;
                    return CreateToken(TokenType.ColonAssign, twoChar, startLine, startColumn, startPosition);
            }
        }

        // Float starting with decimal point (.5, .123)
        if (c == '.' && _position + 1 < _source.Length && char.IsDigit(_source[_position + 1]))
        {
            return LogAndReturn(ReadNumber());
        }

        // Single-character operators and delimiters
        _position++;
        _column++;

        var token = c switch
        {
            '+' => CreateToken(TokenType.Plus, "+", startLine, startColumn, startPosition),
            '-' => CreateToken(TokenType.Minus, "-", startLine, startColumn, startPosition),
            '*' => CreateToken(TokenType.Star, "*", startLine, startColumn, startPosition),
            '/' => CreateToken(TokenType.Slash, "/", startLine, startColumn, startPosition),
            '%' => CreateToken(TokenType.Percent, "%", startLine, startColumn, startPosition),
            '&' => CreateToken(TokenType.Ampersand, "&", startLine, startColumn, startPosition),
            '|' => CreateToken(TokenType.Pipe, "|", startLine, startColumn, startPosition),
            '^' => CreateToken(TokenType.Caret, "^", startLine, startColumn, startPosition),
            '~' => CreateToken(TokenType.Tilde, "~", startLine, startColumn, startPosition),
            '=' => CreateToken(TokenType.Assign, "=", startLine, startColumn, startPosition),
            '<' => CreateToken(TokenType.Less, "<", startLine, startColumn, startPosition),
            '>' => CreateToken(TokenType.Greater, ">", startLine, startColumn, startPosition),
            '?' => CreateToken(TokenType.Question, "?", startLine, startColumn, startPosition),
            '(' => CreateToken(TokenType.LeftParen, "(", startLine, startColumn, startPosition),
            ')' => CreateToken(TokenType.RightParen, ")", startLine, startColumn, startPosition),
            '[' => CreateToken(TokenType.LeftBracket, "[", startLine, startColumn, startPosition),
            ']' => CreateToken(TokenType.RightBracket, "]", startLine, startColumn, startPosition),
            '{' => CreateToken(TokenType.LeftBrace, "{", startLine, startColumn, startPosition),
            '}' => CreateToken(TokenType.RightBrace, "}", startLine, startColumn, startPosition),
            ',' => CreateToken(TokenType.Comma, ",", startLine, startColumn, startPosition),
            ':' => CreateToken(TokenType.Colon, ":", startLine, startColumn, startPosition),
            ';' => CreateToken(TokenType.Semicolon, ";", startLine, startColumn, startPosition),
            '.' => CreateToken(TokenType.Dot, ".", startLine, startColumn, startPosition),
            '@' => CreateToken(TokenType.At, "@", startLine, startColumn, startPosition),
            '!' => CreateToken(TokenType.Bang, "!", startLine, startColumn, startPosition),
            '\\' => CreateToken(TokenType.Backslash, "\\", startLine, startColumn, startPosition),
            _ => throw ReportError($"Unexpected character: '{c}'", startLine, startColumn, DiagnosticCodes.Lexer.UnexpectedCharacter)
        };

        // Track bracket depth for implicit line continuation
        if (c == '(' || c == '[' || c == '{')
        {
            if (_bracketDepth++ == 0)
                _outermostBracketLine = startLine;
        }
        else if (c == ')' || c == ']' || c == '}')
        {
            _bracketDepth--;
            // Prevent negative bracket depth from unmatched closing brackets
            if (_bracketDepth < 0)
                _bracketDepth = 0;
        }

        return token;
    }
}
