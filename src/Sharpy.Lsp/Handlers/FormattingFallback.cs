using System.Text;
using Sharpy.Compiler.Formatting;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Indent-only formatting fallback used when the document fails to parse
/// (so <see cref="Sharpy.Compiler.Formatting.FormatterService"/> can't run).
/// Builds an indent map via the lexer's INDENT/DEDENT tokens and re-indents
/// each line, preserving multi-line string contents. Its output reaches the client only through
/// <see cref="FormattingEdits.CheckedIndentOnly"/>, which applies <see cref="IndentOnlyPreserved"/>.
/// </summary>
internal static class FormattingFallback
{
    /// <summary>
    /// Re-indents the entire document using the lexer-based indent map, at the language's one
    /// indentation unit (<see cref="Compiler.Lexer.Lexer.IndentWidth"/> spaces — never the editor's
    /// tabSize/insertSpaces, indentation.md). Only leading whitespace changes: each line keeps its own
    /// line break (<see cref="LineDiff.Split"/> — <c>\r\n</c>, <c>\n</c> or a lone <c>\r</c>, as the lexer and the
    /// client count lines), so a CRLF document stays CRLF (#2168). A line a bracket the lexer never saw closed freezes
    /// (<see cref="IndentMap.FrozenFrom"/>, R-FU, #2279; the opener line too while its tail holds text, L9) is returned
    /// verbatim, whitespace-only lines included. So is a comment-only line (<see cref="IndentMap.CommentLines"/>: trivia to the
    /// lexer, which has no level for it — R-GD, #2290), even when the code around it is re-indented. Returns the formatted
    /// text; equal to the input if no changes are needed.
    /// </summary>
    internal static string ReindentDocument(string text)
    {
        var map = IndentationService.BuildIndentMap(text);
        var (lines, breaks) = LineDiff.Split(text);
        var formatted = new StringBuilder(text.Length);

        for (var i = 0; i < lines.Count; i++)
        {
            formatted.Append(ReindentLine(map, lines[i], i + 1)); // tokens use 1-based lines
            if (i < breaks.Count)
                formatted.Append(breaks[i]);
        }

        return formatted.ToString();
    }

    /// <summary>
    /// The one per-line rule of both indent-only builders (<see cref="ReindentDocument"/> and
    /// <see cref="SharpyRangeFormattingHandler.ComputeIndentOnlyRangeEdits"/>): 1-based line
    /// <paramref name="number"/> at its level in <paramref name="map"/>, or verbatim where the map says the
    /// line is not the fallback's to move.
    /// </summary>
    internal static string ReindentLine(IndentMap map, string line, int number)
    {
        // A line that starts inside a string literal is its data — kept verbatim, whitespace-only
        // lines included (#2062).
        if (map.LiteralLines.Contains(number))
            return line;

        // A line below a bracket the lexer never saw closed is the bracket's to the lexer (R-FU, #2279).
        if (map.IsFrozenByOpenBracket(number))
            return line;

        // A comment-only line is trivia to the lexer: written as the user wrote it (R-GD, #2290).
        if (map.CommentLines.Contains(number))
            return line;

        var trimmed = line.TrimStart(' ', '\t');
        if (trimmed.Length == 0)
            return "";

        var level = map.LineIndent.TryGetValue(number, out var l) ? l : 0;
        return new string(' ', level * Compiler.Lexer.Lexer.IndentWidth) + trimmed;
    }

    /// <summary>
    /// The check an indent-only edit of an UNPARSEABLE document must pass before it is applied (P22e
    /// decision 8, #2168) — the parseable case is the SPY0912 net's. True iff <paramref name="applied"/>
    /// differs from <paramref name="source"/> only in what indentation means nothing to the lexer:
    /// <list type="number">
    /// <item>the same number of lines, each ending in the same line break;</item>
    /// <item>each line's content after its leading whitespace unchanged (a whitespace-only line may become empty);</item>
    /// <item>the same lines start inside a literal, and each of them is byte-identical;</item>
    /// <item>the indent map's level of every logical-line-start line unchanged — re-indenting ONE line of
    /// an 8-space block moves it out of the block (cell 16);</item>
    /// <item>no more lexer indentation diagnostics (SPY0013, SPY0014) than the source — a dedent between
    /// two widths of the stack keeps its level in the map, which opens a block at the unseen width, while
    /// the lexer reports the line (cell 21). A backstop since clause 6 landed: measured @ 92af80222, every
    /// text this clause refuses clause 6 refuses too (dropped alone, the sweep and every formatting test
    /// stay green), while with clause 6 dropped it still refuses cell 21;</item>
    /// <item>the lexer's block depth (<see cref="BlockDepths"/>) of every logical-line-start line whose
    /// source width is on its enclosing stack unchanged — the map opens a block only after a line ending
    /// in <c>:</c> and compares with itself, so it accepts a property-observer block re-indented one level
    /// too shallow, or a block re-nested to column 0 by triple quotes that re-pair without a lexer error.
    /// A line the lexer drops (<see cref="BlockDepths"/>) is the misindentation the fallback repairs and is exempt.
    /// The line after a line error recovery dropped starts a logical line (<see cref="IndentationService.BuildIndentMap"/>,
    /// R-FU) and is judged here like any other: a re-indent that moves it, or the line after it, a block is refused;</item>
    /// <item>(6b, P22h) every logical-line-start line the applied text EDITS — and the opener line a bracket left open
    /// freezes with its tail (lead ruling L9) — lands on a level of the applied text's width stack: equal to a width on
    /// it, or deeper than its top only after a line that opens a block (unless the line was already deeper than its
    /// stack in the source — an existing unexpected indent, such as a colon-less observer block, is not this text's
    /// doing — or its source width is one the lexer drops: a 2-space body repaired one line at a time). Clause 6 exempts a line whose SOURCE width is on no level, so the line after an error repaired ALONE to 4
    /// spaces under an 8-space body (<c>    y = 1</c> on the stack <c>[0, 8]</c>) passed it while the lexer, whose stack
    /// restarts at <c>[0]</c> after the recovery, reads the next 8-space line one block deeper; and a misindented line
    /// above a frozen opener repaired to 4 spaces (<c>q</c> 10 → 4 above an opener at 8) strands the opener one block
    /// deeper. An unchanged line keeps its exemption: it is not this text's doing;</item>
    /// <item>(6c, P22h, lead rulings L6, L8, L11) every line whose level is unknown (<see cref="IndentMap.UnplacedLines"/>)
    /// byte-identical: below a dropped line that could open a block (the lexer read a
    /// <c>:</c> at bracket depth 0, or could not read its end), its putative body at any width with the header itself (<c>    if foo($):</c> / <c>      y = 1</c>: moving the body
    /// to 4 spaces takes it out of the <c>if</c> — clause 6 exempts its SPY0013 width and 4 lands on a level); below any
    /// other dropped line, a recovery line one indentation unit or more deeper (A8 at width 12) and every later deeper
    /// line, with the dropped line — each body to the first line at or above the dropped width, nested bodies keeping
    /// the shallowest bound;</item>
    /// <item>(7, P22h, R-FU, #2279) every line from <see cref="IndentMap.FrozenFrom"/> on — a bracket the lexer never saw
    /// closed, so every later line is the bracket's, and the opener moves only with its tail (L9) — byte-identical: the
    /// builders never edit one, and a builder that forgets is refused here. (L5's clause 7b — a line on its level above a
    /// frozen tail keeps its width — was retired with L9: once the opener is frozen and judged by 6b, re-indenting the
    /// lines above it either moves the opener off its level or pushes it after a line that opens no block; removing 7b
    /// left every test and the route-parity sweep green, P22h R2 mutation (i).)</item>
    /// <item>(8, P22i, R-GD, #2290) every comment-only line (<see cref="IndentMap.CommentLines"/>) byte-identical: trivia to the
    /// lexer, which reads no level from it — the builders return it verbatim, and a builder that forgets is refused here. A
    /// comment in a putative body is held by this clause alone: the width loop skips it before 6c's set is built.</item>
    /// </list>
    /// Lines are the client's and the lexer's (<see cref="LineDiff.Split"/>: <c>\r\n</c>, <c>\n</c> or a lone
    /// <c>\r</c>), so the text judged is the text the client applies (#2168).
    /// </summary>
    internal static bool IndentOnlyPreserved(string source, string applied)
    {
        var (sourceLines, sourceBreaks) = LineDiff.Split(source);
        var (appliedLines, appliedBreaks) = LineDiff.Split(applied);
        if (sourceLines.Count != appliedLines.Count || !sourceBreaks.SequenceEqual(appliedBreaks, StringComparer.Ordinal))
            return false;

        for (var i = 0; i < sourceLines.Count; i++)
        {
            if (!string.Equals(sourceLines[i].TrimStart(' ', '\t'), appliedLines[i].TrimStart(' ', '\t'), StringComparison.Ordinal))
                return false;
        }

        var before = IndentationService.BuildIndentMap(source);
        var after = IndentationService.BuildIndentMap(applied);

        // Clause 7: no line a bracket the lexer never saw closed freezes changes (R-FU, L9).
        for (var line = before.FrozenFrom ?? sourceLines.Count + 1; line <= sourceLines.Count; line++)
        {
            if (!string.Equals(sourceLines[line - 1], appliedLines[line - 1], StringComparison.Ordinal))
                return false;
        }

        // Clause 6c: no line whose level is unknown below a dropped line changes (lead rulings L6, L8, L11).
        foreach (var line in before.UnplacedLines)
        {
            if (!string.Equals(sourceLines[line - 1], appliedLines[line - 1], StringComparison.Ordinal))
                return false;
        }

        // Clause 8: no comment-only line changes — trivia to the lexer (R-GD, #2290).
        foreach (var line in before.CommentLines)
        {
            if (!string.Equals(sourceLines[line - 1], appliedLines[line - 1], StringComparison.Ordinal))
                return false;
        }

        if (!before.LiteralLines.SetEquals(after.LiteralLines))
            return false;
        foreach (var line in before.LiteralLines)
        {
            if (!string.Equals(sourceLines[line - 1], appliedLines[line - 1], StringComparison.Ordinal))
                return false;
        }

        foreach (var line in before.LogicalLineStarts)
        {
            if (!after.LogicalLineStarts.Contains(line)
                || !before.LineIndent.TryGetValue(line, out var level)
                || !after.LineIndent.TryGetValue(line, out var appliedLevel)
                || level != appliedLevel)
                return false;
        }

        if (after.IndentationDiagnostics > before.IndentationDiagnostics)
            return false;

        // The opener is frozen with its tail while a line below it holds text (L9): 6b judges it.
        var frozenTail = before.OpenBracketLine is { } opener && before.FrozenFrom == opener;
        var appliedDepths = BlockDepths(appliedLines, after.LogicalLineStarts, out var appliedPushes);
        var sourceDepths = BlockDepths(sourceLines, before.LogicalLineStarts, out var sourcePushes);
        var appliedStarts = after.LogicalLineStarts.Order().ToList();
        foreach (var (line, depth) in sourceDepths)
        {
            // Clause 6: the depth of a line on its enclosing stack is kept.
            var judged = appliedDepths.TryGetValue(line, out var appliedDepth);
            if (depth >= 0 && (!judged || appliedDepth != depth))
                return false;
            // Clause 6b: an edited line, or the frozen opener, lands on a level — deeper than the top only after a line that
            // opens a block, unless it was already deeper than its stack in the source.
            var edited = !string.Equals(sourceLines[line - 1], appliedLines[line - 1], StringComparison.Ordinal);
            if (edited || (frozenTail && line == before.OpenBracketLine))
            {
                if (judged && appliedDepth == OnNoLevel)
                    return false;
                // A dropped source width (SPY0013, a tab) is the misindentation a repair fixes line by line: a 2-space
                // body repaired one line at a time sits deeper than its unrepaired siblings for a while.
                if (depth != Dropped && appliedPushes.Contains(line) && !sourcePushes.Contains(line)
                    && !after.BlockOpeners.Contains(PreviousStart(appliedStarts, line)))
                    return false;
            }
        }

        return true;
    }

    /// <summary>A <see cref="BlockDepths"/> value: a width that is a multiple of <see cref="Compiler.Lexer.Lexer.IndentWidth"/>, tab-free, on no level of the stack (SPY0014).</summary>
    private const int OnNoLevel = -2;

    /// <summary>A <see cref="BlockDepths"/> value: a width that is not a multiple of <see cref="Compiler.Lexer.Lexer.IndentWidth"/> (SPY0013) or is indented with a tab.</summary>
    private const int Dropped = -1;

    /// <summary>
    /// The block depth of each logical-line-start line by the lexer's width rule: a width stack over the
    /// lines' leading whitespace, in line order — a wider line pushes; a narrower line pops to an EQUAL
    /// width. Unlike the indent map, a deeper line opens a block whatever ends the line above it, and a
    /// dedent between two widths opens nothing (<paramref name="pushes"/>: the lines that pushed). A line the lexer
    /// reports and drops has no depth (negative), and
    /// so is exempt from clause 6's comparison: a width on no enclosing level (<see cref="OnNoLevel"/>, SPY0014)
    /// leaves the stack as it was; a width that is not a multiple of <see cref="Compiler.Lexer.Lexer.IndentWidth"/>
    /// (SPY0013) or is indented with a tab (<see cref="Dropped"/>) still moves it — a 2-space document's nesting is the
    /// structure its re-indent to 4 spaces must keep.
    /// </summary>
    private static Dictionary<int, int> BlockDepths(IReadOnlyList<string> lines, HashSet<int> logicalLineStarts, out HashSet<int> pushes)
    {
        pushes = new HashSet<int>();
        var depths = new Dictionary<int, int>();
        var widths = new List<int> { 0 };
        foreach (var line in logicalLineStarts.OrderBy(l => l))
        {
            var text = lines[line - 1];
            var indent = text.Substring(0, text.Length - text.TrimStart(' ', '\t').Length);
            var width = indent.Length;
            int depth;
            if (width > widths[^1])
            {
                widths.Add(width);
                depth = widths.Count - 1;
                pushes.Add(line);
            }
            else
            {
                depth = widths.IndexOf(width);
                if (depth >= 0)
                    widths.RemoveRange(depth + 1, widths.Count - depth - 1);
            }

            var dropped = width % Compiler.Lexer.Lexer.IndentWidth != 0 || indent.Contains('\t', StringComparison.Ordinal);
            depths[line] = dropped ? Dropped : depth < 0 ? OnNoLevel : depth;
        }

        return depths;
    }

    /// <summary>The logical-line start before <paramref name="line"/> in the ordered <paramref name="starts"/>, or 0.</summary>
    private static int PreviousStart(List<int> starts, int line)
    {
        var index = starts.BinarySearch(line);
        if (index < 0)
            index = ~index;
        return index > 0 ? starts[index - 1] : 0;
    }
}
