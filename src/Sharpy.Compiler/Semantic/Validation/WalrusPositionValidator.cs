using System.Collections.Immutable;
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

    private void CheckIterables(ImmutableArray<ComprehensionClause> clauses)
    {
        foreach (var clause in clauses.OfType<ForClause>())
        {
            // Only through child expressions: a nested comprehension's clauses are not entered.
            if (AstHelper.ContainsDescendant(
                clause.Iterator, n => n is WalrusExpression, stopAt: n => n is not Expression))
            {
                AddError(
                    "Assignment expression cannot be used in a comprehension iterable expression",
                    clause.Iterator.LineStart, clause.Iterator.ColumnStart,
                    DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition);
            }
        }
    }

    public override void VisitListComprehension(ListComprehension node)
    {
        CheckIterables(node.Clauses);
        base.VisitListComprehension(node);
    }

    public override void VisitSetComprehension(SetComprehension node)
    {
        CheckIterables(node.Clauses);
        base.VisitSetComprehension(node);
    }

    public override void VisitDictComprehension(DictComprehension node)
    {
        CheckIterables(node.Clauses);
        base.VisitDictComprehension(node);
    }

    public override void VisitDictSpreadComprehension(DictSpreadComprehension node)
    {
        CheckIterables(node.Clauses);
        base.VisitDictSpreadComprehension(node);
    }

    public override void VisitGeneratorExpression(GeneratorExpression node)
    {
        CheckIterables(node.Clauses);
        base.VisitGeneratorExpression(node);
    }
}
