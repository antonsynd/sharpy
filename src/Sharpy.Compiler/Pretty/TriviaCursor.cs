using Sharpy.Compiler.Lexer;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Pretty;

/// <summary>
/// Where a blank-line run sits in the token stream (P50 Design Decision 1, R-ET #2239). The formatter
/// writes a <see cref="Between"/> run as one blank line and every other placement as none: a body's
/// first line, the file's first line, the lines between a decorator and what it decorates, and the end of
/// the file carry no blank line. <see cref="Unknown"/>: the cursor has no token stream (built from the AST).
/// </summary>
internal enum BlankRunPlacement
{
    /// <summary>Between two items (code or own-line comments) — after a comment, a statement, a block, before a clause header.</summary>
    Between,

    /// <summary>The first item of a body: the run follows the body's <c>Indent</c> with no comment before it.</summary>
    BodyStart,

    /// <summary>Before any code, with no comment before it.</summary>
    ModuleStart,

    /// <summary>Right after a decorator line (between two decorators, or before the decorated header).</summary>
    AfterDecorator,

    /// <summary>At the end of the file, with no comment after it.</summary>
    EndOfFile,

    /// <summary>No token stream to read the placement from.</summary>
    Unknown,
}

/// <summary>
/// The unparser's ONE comment mechanism (P22b Design Decision 3, #2077): every comment and blank
/// line of the source, in source order, consumed from the head at <b>anchors</b> as the unparser
/// writes the tree. An anchor at line L first takes everything before L (written as full lines),
/// then the comments INSIDE its header's line range (which make the header verbatim, Decision 5),
/// then the inline comment that ends its header line (appended to the written header). A body's
/// end takes the own-line comments at or right of its column that precede the next code; the
/// module's end takes the rest. Because the cursor only ever advances, a comment no anchor claims
/// is written by the next anchor instead of being dropped — a new clause or line kind is covered
/// by construction, not by another per-node trivia field.
/// <para>Built from the trivia-preserving token stream and its source text
/// (<see cref="FromTokens"/>, the formatter's path), or — when only the AST is at hand — from the
/// statement trivia the parser attached (<see cref="FromAst"/>; no body-end, docstring or
/// verbatim facts, so it writes what the old per-statement writers wrote).</para>
/// </summary>
internal sealed class TriviaCursor
{
    private readonly List<Trivia> _items;
    private int _head;

    // Facts of the token stream (null when built from the AST).
    private readonly string? _source;
    private readonly List<Token>? _codeTokens;
    private readonly int[]? _codePositions;
    private readonly List<int>? _boundaries;
    private readonly int[]? _codeLines;
    private readonly HashSet<int>? _linesStartingInsideLiteral;
    private readonly List<int>? _lineStarts;
    private readonly Dictionary<Trivia, BlankRunPlacement>? _placements;

    private TriviaCursor(List<Trivia> items, string? source, List<Token>? codeTokens, List<int>? boundaries,
        int[]? codeLines, HashSet<int>? linesStartingInsideLiteral, Dictionary<Trivia, BlankRunPlacement>? placements = null)
    {
        _items = items;
        _placements = placements;
        _source = source;
        _codeTokens = codeTokens;
        _codePositions = codeTokens?.Select(t => t.Position).ToArray();
        _boundaries = boundaries;
        _codeLines = codeLines;
        _linesStartingInsideLiteral = linesStartingInsideLiteral;
        if (source != null)
        {
            // Line breaks as the lexer counts them: \r\n, \n and a lone \r each end a line.
            _lineStarts = new List<int> { 0 };
            for (int i = 0; i < source.Length; i++)
            {
                var c = source[i];
                if (c == '\r' && i + 1 < source.Length && source[i + 1] == '\n')
                    i++;
                if (c == '\n' || c == '\r')
                    _lineStarts.Add(i + 1);
            }
        }
    }

    /// <summary>The cursor for <paramref name="options"/>: the source's token stream when given, else the AST's statement trivia when trivia is preserved, else none.</summary>
    public static TriviaCursor? Create(UnparseOptions options, Node root)
    {
        if (options.SourceTokens != null && options.SourceText != null)
            return FromTokens(options.SourceTokens, options.SourceText);
        return options.PreserveTrivia ? FromAst(root) : null;
    }

    /// <summary>
    /// Every comment and blank-line item of <paramref name="tokens"/> (lexed with trivia from
    /// <paramref name="source"/>), in source order. A comment inside a multi-line f-/t-string
    /// replacement field is one of them: it lies inside its statement's header range, so it makes
    /// the header verbatim like any inner comment (lead ruling (b), P22b Phase 4 Task 3) — the
    /// f-string unparser never has to carry it.
    /// </summary>
    public static TriviaCursor FromTokens(IReadOnlyList<Token> tokens, string source)
    {
        var literals = LiteralSpans.Of(tokens);
        var collected = new List<Trivia>();
        var boundaries = new List<int>();
        var codeTokens = new List<Token>();
        var placements = new Dictionary<Trivia, BlankRunPlacement>(ReferenceEqualityComparer.Instance);
        Token? previous = null;
        Token? lineFirst = null;
        Token? previousLineFirst = null;
        var seenCode = false;
        foreach (var token in tokens)
        {
            var leading = token.LeadingTrivia;
            if (leading != null)
            {
                for (var k = 0; k < leading.Count; k++)
                {
                    if (leading[k].Kind == TriviaKind.BlankLines)
                        placements[leading[k]] = PlacementOf(token, leading, k, previous, previousLineFirst, seenCode);
                }
            }

            Add(leading);
            Add(token.TrailingTrivia);
            if (token.Position >= 0 && token.Type != TokenType.Indent && token.Type != TokenType.Dedent)
            {
                boundaries.Add(token.Position);
                if (token.Type is not (TokenType.Newline or TokenType.Eof))
                    codeTokens.Add(token);
            }

            if (token.Type == TokenType.Newline)
            {
                if (lineFirst != null)
                    previousLineFirst = lineFirst;
                lineFirst = null;
            }
            else if (token.Type is not (TokenType.Indent or TokenType.Dedent or TokenType.Eof))
            {
                lineFirst ??= token;
                seenCode = true;
            }

            previous = token;
        }

        // OrderBy is stable: a blank-line run and the comment line that ends it share a position, and
        // the run comes first (an unstable sort could write the comment above the blank line).
        var items = collected.OrderBy(t => t.Position).ToList();
        boundaries.AddRange(items.Where(t => t.Kind == TriviaKind.Comment).Select(t => t.Position));
        boundaries.Sort();
        codeTokens.Sort((a, b) => a.Position.CompareTo(b.Position));
        var codeLines = codeTokens.Select(t => t.Line).Distinct().OrderBy(l => l).ToArray();
        return new TriviaCursor(items, source, codeTokens, boundaries, codeLines,
            LiteralSpans.LinesStartingInside(source, literals), placements);

        void Add(IReadOnlyList<Trivia>? trivia)
        {
            if (trivia != null)
                collected.AddRange(trivia);
        }
    }

    /// <summary>
    /// The placement of the blank-line run at <paramref name="index"/> of <paramref name="carrier"/>'s
    /// leading trivia (the run is recorded on the token after it): at the end of the file when the
    /// carrier is <c>Eof</c> and no comment follows the run; between items when a comment precedes it on
    /// the carrier; else, as the first item before its carrier, at the module start before any code, at
    /// a body start right after an <c>Indent</c>, after a decorator when the previous logical line starts
    /// with <c>@</c>, and between items otherwise.
    /// </summary>
    private static BlankRunPlacement PlacementOf(Token carrier, IReadOnlyList<Trivia> leading, int index, Token? previous, Token? previousLineFirst, bool seenCode)
    {
        if (carrier.Type == TokenType.Eof && !leading.Skip(index + 1).Any(t => t.Kind == TriviaKind.Comment))
            return BlankRunPlacement.EndOfFile;
        if (index > 0)
            return BlankRunPlacement.Between;
        if (!seenCode)
            return BlankRunPlacement.ModuleStart;
        if (previous?.Type == TokenType.Indent)
            return BlankRunPlacement.BodyStart;
        if (previousLineFirst?.Type == TokenType.At)
            return BlankRunPlacement.AfterDecorator;
        return BlankRunPlacement.Between;
    }

    /// <summary>Where the blank-line run <paramref name="run"/> sits (<see cref="BlankRunPlacement.Unknown"/> for a cursor without a token stream, or a trivia it did not collect).</summary>
    public BlankRunPlacement PlacementOf(Trivia run)
        => _placements != null && _placements.TryGetValue(run, out var placement) ? placement : BlankRunPlacement.Unknown;

    /// <summary>The trivia the parser attached to statements (leading and trailing), in source order.</summary>
    public static TriviaCursor FromAst(Node root)
    {
        var items = new List<Trivia>();
        var seen = new HashSet<Trivia>(ReferenceEqualityComparer.Instance);
        Collect(root);
        // OrderBy is stable: synthetic trivia without positions keeps its tree order.
        var ordered = items.OrderBy(t => t.Position).ToList();
        return new TriviaCursor(ordered, null, null, null, null, null);

        void Collect(Node node)
        {
            if (node is Statement)
            {
                foreach (var t in node.LeadingTrivia ?? Array.Empty<Trivia>())
                    if (seen.Add(t))
                        items.Add(t);
                foreach (var t in node.TrailingTrivia ?? Array.Empty<Trivia>())
                    if (seen.Add(t))
                        items.Add(t);
            }

            foreach (var child in node.GetChildNodes())
                Collect(child);
        }
    }

    /// <summary>True when the cursor reads the token stream (body-end, docstring and verbatim facts are available).</summary>
    public bool HasSource => _source != null;

    /// <summary>The source text the tokens were lexed from (null for an AST-built cursor).</summary>
    public string? Source => _source;

    /// <summary>Everything before <paramref name="line"/>: own-line comments and blank lines — and an inline comment no anchor claimed, which is then written on its own line rather than dropped.</summary>
    public List<Trivia> TakeBefore(int line)
    {
        var taken = new List<Trivia>();
        // A blank-line run is recorded on the line that ends it — the anchor's own first line — so
        // it is taken here too, never mistaken for an inner comment of the anchor.
        while (_head < _items.Count
            && (_items[_head].Line < line || (_items[_head].Kind == TriviaKind.BlankLines && _items[_head].Line == line)))
            taken.Add(_items[_head++]);
        return taken;
    }

    /// <summary>
    /// The items before <paramref name="line"/> (as <see cref="TakeBefore"/> takes them) up to and
    /// including the LAST blank-line run among them: what a blank line separates from the anchor at
    /// <paramref name="line"/>. The comments after that run — directly above the anchor — stay pending
    /// for it. Empty when no run precedes the anchor.
    /// </summary>
    public List<Trivia> TakeDetached(int line)
    {
        var end = _head - 1;
        for (var j = _head; j < _items.Count; j++)
        {
            var t = _items[j];
            if (!(t.Line < line || (t.Kind == TriviaKind.BlankLines && t.Line == line)))
                break;
            if (t.Kind == TriviaKind.BlankLines)
                end = j;
        }

        var taken = new List<Trivia>();
        while (_head <= end)
            taken.Add(_items[_head++]);
        return taken;
    }

    /// <summary>The comments on lines [<paramref name="lineStart"/>, <paramref name="lineEnd"/>] other than the inline comment that ends line <paramref name="lineEnd"/> — a header's INNER comments.</summary>
    public List<Trivia> TakeInner(int lineStart, int lineEnd)
    {
        var taken = new List<Trivia>();
        while (_head < _items.Count)
        {
            var t = _items[_head];
            if (t.Kind != TriviaKind.Comment || t.Line < lineStart || t.Line > lineEnd || (t.IsInline && t.Line == lineEnd))
                break;
            taken.Add(t);
            _head++;
        }
        return taken;
    }

    /// <summary>The inline comment(s) ending line <paramref name="line"/>.</summary>
    public List<Trivia> TakeInline(int line)
    {
        var taken = new List<Trivia>();
        while (_head < _items.Count && _items[_head].IsInline && _items[_head].Line == line)
            taken.Add(_items[_head++]);
        return taken;
    }

    /// <summary>
    /// The end of the bodies closing after line <paramref name="lastLine"/>: the own-line comments at
    /// the head whose column is at or right of the OUTERMOST closing body's
    /// <paramref name="column"/> and that precede the first code after <paramref name="lastLine"/>
    /// (blank lines between them included). The caller assigns each to the deepest closing body at
    /// or left of its column. Empty for an AST-built cursor.
    /// </summary>
    public List<Trivia> TakeBodyEnd(int column, int lastLine)
    {
        var taken = new List<Trivia>();
        if (_codeLines == null || column <= 0)
            return taken;
        var nextCode = NextCodeLine(lastLine);
        var committed = _head;
        for (var j = _head; j < _items.Count; j++)
        {
            var t = _items[j];
            if (t.Line >= nextCode)
                break;
            if (t.Kind == TriviaKind.BlankLines)
                continue;
            if (t.IsInline || t.Column < column)
                break;
            committed = j + 1;
        }

        while (_head < committed)
            taken.Add(_items[_head++]);
        return taken;
    }

    /// <summary>Everything left (end of module).</summary>
    public List<Trivia> TakeAll()
    {
        var taken = new List<Trivia>();
        while (_head < _items.Count)
            taken.Add(_items[_head++]);
        return taken;
    }

    /// <summary>The column of the first code token after line <paramref name="afterLine"/>; 0 at the end of the source (every open body closes).</summary>
    public int NextCodeColumn(int afterLine)
    {
        var line = NextCodeLine(afterLine);
        if (line == int.MaxValue || _codeTokens == null)
            return 0;
        return _codeTokens.First(t => t.Line == line).Column;
    }

    /// <summary>True when code follows the code ending at <paramref name="parserEnd"/> on the same source line.</summary>
    public bool CodeFollowsOnLine(int parserEnd)
    {
        if (_codeTokens == null)
            return false;
        var end = SourceEnd(parserEnd);
        var next = CountBelow(_codePositions!, end);
        return next < _codeTokens.Count && _codeTokens[next].Line == EndLineOf(parserEnd);
    }

    /// <summary>True when only whitespace precedes <paramref name="offset"/> on its source line.</summary>
    public bool StartsLine(int offset)
    {
        if (_source == null)
            return true;
        for (var i = offset - 1; i >= 0; i--)
        {
            var c = _source[i];
            if (c == '\n' || c == '\r')
                return true;
            if (c != ' ' && c != '\t')
                return false;
        }
        return true;
    }

    private int NextCodeLine(int afterLine)
    {
        var lines = _codeLines!;
        // "at most afterLine" is "below afterLine + 1", except at int.MaxValue, where the sum would wrap.
        var next = afterLine == int.MaxValue ? lines.Length : CountBelow(lines, afterLine + 1);
        return next < lines.Length ? lines[next] : int.MaxValue;
    }

    /// <summary>How many items of the ascending list <paramref name="sorted"/> are less than <paramref name="limit"/>: the index of the first that is not.</summary>
    private static int CountBelow(IReadOnlyList<int> sorted, int limit)
    {
        int lo = 0, hi = sorted.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (sorted[mid] < limit)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo;
    }

    /// <summary>
    /// Where the docstring that is the first code after <paramref name="afterOffset"/> (a header's
    /// end, or 0 for the module's docstring) lies: its first line and its source extent
    /// [<paramref name="startOffset"/>, <paramref name="endOffset"/>) — the anchor's range and, when
    /// a comment sits inside a parenthesized docstring, its verbatim slice.
    /// </summary>
    public bool TryFindDocString(int afterOffset, out int startLine, out int startOffset, out int endOffset)
    {
        startLine = startOffset = endOffset = 0;
        if (_codeTokens == null || _source == null)
            return false;
        var index = _codeTokens.FindIndex(t => t.Position >= afterOffset);
        if (index < 0)
            return false;
        // A parenthesized docstring (`("Doc.")`) is one too: it runs to the matching `)`.
        var depth = 0;
        var first = _codeTokens[index];
        for (var i = index; i < _codeTokens.Count; i++)
        {
            var token = _codeTokens[i];
            if (token.Type == TokenType.LeftParen)
            {
                depth++;
                continue;
            }
            if (depth == 0 && token.Type is not (TokenType.String or TokenType.RawString))
                return false;
            if (token.Type == TokenType.RightParen)
                depth--;
            if (depth > 0)
                continue;
            startLine = first.Line;
            startOffset = first.Position;
            endOffset = Math.Min(_source.Length, token.Position + token.Length);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The exclusive source offset where the code ending at <paramref name="parserEnd"/> really
    /// ends. A span the parser computed from a token's length is not a source offset for every
    /// token — a numeric literal's <c>Value</c> is normalised (<c>.5</c> reads <c>0.5</c>,
    /// <c>1_000</c> reads <c>1000</c>) and it records no source length — so the end is re-derived
    /// from the source: the last code token starting before <paramref name="parserEnd"/> ends where
    /// the next token or comment begins, less the whitespace between them.
    /// </summary>
    public int SourceEnd(int parserEnd)
    {
        if (_codeTokens == null || _boundaries == null || _source == null)
            return parserEnd;
        var tokensBefore = CountBelow(_codePositions!, parserEnd);
        if (tokensBefore == 0)
            return parserEnd;

        var last = _codeTokens[tokensBefore - 1];
        var next = CountBelow(_boundaries, last.Position + 1);
        var end = next < _boundaries.Count ? Math.Min(_source.Length, _boundaries[next]) : _source.Length;
        while (end > last.Position + 1 && char.IsWhiteSpace(_source[end - 1]))
            end--;
        return end;
    }

    /// <summary>
    /// The 1-based line on which the code ending at <paramref name="parserEnd"/> really ends (see
    /// <see cref="SourceEnd"/>), or 0 for an AST-built cursor. A header's end LINE is derived from
    /// its end OFFSET: several statement kinds record <c>LineEnd</c> as the line of the token after
    /// the statement (the next statement's), so a line field cannot bound the header.
    /// </summary>
    public int EndLineOf(int parserEnd)
    {
        if (_lineStarts == null || parserEnd <= 0)
            return 0;
        var last = Math.Max(0, SourceEnd(parserEnd) - 1);
        return CountBelow(_lineStarts, last + 1);
    }

    /// <summary>The 0-based column of <paramref name="offset"/> in its source line.</summary>
    public int ColumnOf(int offset)
    {
        var lineStart = offset;
        while (lineStart > 0 && _source![lineStart - 1] != '\n' && _source[lineStart - 1] != '\r')
            lineStart--;
        return offset - lineStart;
    }

    /// <summary>True when source line <paramref name="line"/> (1-based) starts inside a string or f-/t-string literal.</summary>
    public bool LineStartsInsideLiteral(int line) => _linesStartingInsideLiteral?.Contains(line) == true;
}
