using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Pretty;

internal sealed partial class UnparseVisitor
{
    public override void VisitWildcardPattern(WildcardPattern node)
    {
        _w.Write("_");
    }

    public override void VisitBindingPattern(BindingPattern node)
    {
        Visit(node.Name);
        if (node.Type != null)
        {
            _w.Write(": ");
            WriteTypeAnnotation(node.Type);
        }
    }

    public override void VisitLiteralPattern(LiteralPattern node)
    {
        Visit(node.Literal);
    }

    public override void VisitTypePattern(TypePattern node)
    {
        WriteTypeAnnotation(node.Type);
        _w.Write("()");
    }

    public override void VisitTuplePattern(TuplePattern node)
    {
        _w.Write("(");
        WriteSeparated(node.Elements, Visit);
        if (node.Elements.Length == 1)
            _w.Write(",");
        _w.Write(")");
    }

    public override void VisitListPattern(ListPattern node)
    {
        _w.Write("[");
        WriteSeparated(node.Elements, Visit);
        _w.Write("]");
    }

    public override void VisitStarPattern(StarPattern node)
    {
        _w.Write("*");
        if (node.Capture != null)
            Visit(node.Capture);
    }

    public override void VisitOrPattern(OrPattern node)
    {
        // `as` is the outermost combinator (PEP 634, #1663): an as-pattern that is an
        // ALTERNATIVE only got there through parentheses, and must leave with them —
        // `float() as f | list() as f` re-parses as a syntax error.
        WriteSeparated(node.Alternatives, p => VisitPatternOperand(p, parenthesize: p is AsPattern), " | ");
    }

    public override void VisitAndPattern(AndPattern node)
    {
        // 'and' binds tighter than '|' and 'as' (#991, #1663): either as an operand needs parens.
        VisitPatternOperand(node.Left, parenthesize: node.Left is AsPattern or OrPattern);
        _w.Write(" and ");
        VisitPatternOperand(node.Right, parenthesize: node.Right is AsPattern or OrPattern);
    }

    private void VisitPatternOperand(Pattern operand, bool parenthesize)
    {
        if (!parenthesize)
        {
            Visit(operand);
            return;
        }
        _w.Write("(");
        Visit(operand);
        _w.Write(")");
    }

    public override void VisitAsPattern(AsPattern node)
    {
        Visit(node.Inner);
        _w.Write(" as ");
        Visit(node.Name);
    }

    public override void VisitGuardPattern(GuardPattern node)
    {
        // Only parentheses make one (RFC 3637), so it leaves with them: `case ((1 if c), y)`. The guard of a whole
        // case is WriteMatchCase's.
        _w.Write("(");
        Visit(node.Inner);
        _w.Write(" if ");
        Visit(node.Guard);
        _w.Write(")");
    }

    public override void VisitMemberAccessPattern(MemberAccessPattern node)
    {
        WriteDottedName(node.Parts, node.BacktickEscapedParts);
    }

    public override void VisitRelationalPattern(RelationalPattern node)
    {
        _w.Write(RelationalOperatorText(node.Operator));
        _w.Write(" ");
        Visit(node.Value);
    }

    public override void VisitPropertyPatternField(PropertyPatternField node)
    {
        WriteName(node.Name, node.IsNameBacktickEscaped);
        _w.Write("=");
        Visit(node.Pattern);
    }

    public override void VisitPropertyPattern(PropertyPattern node)
    {
        if (node.Type != null)
        {
            WriteTypeAnnotation(node.Type);
        }
        _w.Write("(");
        WriteSeparated(node.Fields, Visit);
        _w.Write(")");
    }

    public override void VisitPositionalPattern(PositionalPattern node)
    {
        if (node.Type != null)
        {
            WriteTypeAnnotation(node.Type);
        }
        _w.Write("(");
        WriteSeparated(node.Elements, Visit);
        _w.Write(")");
    }
}
