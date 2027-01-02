using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Refuses a walrus in a comprehension's iterable (PEP 572, SPY0704). A keyword walrus with no construct to live in is
/// refused under the same code by the checker, which knows the scope it stands in.
/// </summary>
internal class WalrusPositionValidator : ValidatingAstWalker
{
    public override string Name => "WalrusPositionValidator";
    public override int Order => 408;

    public override void VisitForClause(ForClause node)
    {
        // Only through child expressions: a nested comprehension's clauses are visited as their own.
        if (AstHelper.ContainsDescendant(node.Iterator, static n => n is WalrusExpression, stopAt: static n => n is not Expression))
        {
            AddError(
                "Assignment expression cannot be used in a comprehension iterable expression",
                node.Iterator.LineStart, node.Iterator.ColumnStart,
                DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition);
        }

        base.VisitForClause(node);
    }
}
