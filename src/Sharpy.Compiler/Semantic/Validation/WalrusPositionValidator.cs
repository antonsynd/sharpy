using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates PEP 572 restrictions on walrus expressions in comprehensions:
/// - Walrus in comprehension iterable position (SPY0704)
/// - Walrus rebinding the iteration variable (SPY0704)
/// </summary>
internal class WalrusPositionValidator : ValidatingAstWalker
{
    public override string Name => "WalrusPositionValidator";
    public override int Order => 408;

    private void CheckComprehension(ImmutableArray<ComprehensionClause> clauses, params Expression[] elements)
    {
        using var orderProbe17 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:18");
        orderProbe17.At(19);
        var allTargetNames = new HashSet<string>();

        orderProbe17.At(21);
        foreach (var clause in clauses)
        {
            if (clause is ForClause forClause)
            {
                using var orderProbe23 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:24");
                orderProbe23.At(25);
                if (ContainsWalrus(forClause.Iterator))
                {
                    AddError(
                        "Assignment expression cannot be used in a comprehension iterable expression",
                        forClause.Iterator.LineStart, forClause.Iterator.ColumnStart,
                        DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition);
                }

                orderProbe23.At(33);
                CollectTargetNamesRecursive(forClause.Target, allTargetNames);
            }
        }

        orderProbe17.At(37);
        if (allTargetNames.Count > 0)
        {
            using var orderProbe37 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:38");
            orderProbe37.At(39);
            foreach (var element in elements)
                CheckWalrusRebindingInNode(element, allTargetNames);

            orderProbe37.At(42);
            foreach (var clause in clauses)
                CheckWalrusRebindingInNode(clause, allTargetNames);
        }
    }

    private static void CollectTargetNamesRecursive(Expression target, HashSet<string> names)
    {
        if (target is Identifier id)
            names.Add(id.Name);
        else if (target is TupleLiteral tuple)
        {
            foreach (var elem in tuple.Elements)
                CollectTargetNamesRecursive(elem, names);
        }
        else if (target is StarExpression star)
            CollectTargetNamesRecursive(star.Operand, names);
    }

    private void CheckWalrusRebindingInNode(Node node, HashSet<string> targetNames)
    {
        using var orderProbe60 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:61");
        orderProbe60.At(62);
        if (node is WalrusExpression walrus && targetNames.Contains(walrus.Target))
        {
            using var orderProbe62 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:63");
            orderProbe62.At(64);
            AddError(
                $"Assignment expression cannot rebind comprehension iteration variable '{walrus.Target}'",
                walrus.LineStart, walrus.ColumnStart,
                DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition);
            orderProbe62.At(68);
            return;
        }

        orderProbe60.At(71);
        if (node is ForClause)
            return;

        orderProbe60.At(74);
        foreach (var child in node.GetChildNodes())
            CheckWalrusRebindingInNode(child, targetNames);
    }

    private static bool ContainsWalrus(Expression expr)
    {
        using var orderProbe78 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:79");
        orderProbe78.At(80);
        if (expr is WalrusExpression)
            return true;

        orderProbe78.At(83);
        foreach (var child in expr.GetChildNodes())
        {
            if (child is Expression childExpr && ContainsWalrus(childExpr))
                return true;
        }
        orderProbe78.At(88);
        return false;
    }

    public override void VisitListComprehension(ListComprehension node)
    {
        using var orderProbe91 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:92");
        orderProbe91.At(93);
        CheckComprehension(node.Clauses, node.Element);
        orderProbe91.At(94);
        base.VisitListComprehension(node);
    }

    public override void VisitSetComprehension(SetComprehension node)
    {
        using var orderProbe97 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:98");
        orderProbe97.At(99);
        CheckComprehension(node.Clauses, node.Element);
        orderProbe97.At(100);
        base.VisitSetComprehension(node);
    }

    public override void VisitDictComprehension(DictComprehension node)
    {
        using var orderProbe103 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:104");
        orderProbe103.At(105);
        CheckComprehension(node.Clauses, node.Key, node.Value);
        orderProbe103.At(106);
        base.VisitDictComprehension(node);
    }

    public override void VisitGeneratorExpression(GeneratorExpression node)
    {
        using var orderProbe109 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("WalrusPositionValidator.cs:110");
        orderProbe109.At(111);
        CheckComprehension(node.Clauses, node.Element);
        orderProbe109.At(112);
        base.VisitGeneratorExpression(node);
    }
}
