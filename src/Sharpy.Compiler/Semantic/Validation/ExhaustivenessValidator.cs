using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates that match statements and expressions are exhaustive for enum, bool, and tagged union scrutinee types.
/// Match statements emit a warning (SPY0463) for non-exhaustive matches;
/// match expressions emit an error (SPY0416) since they must produce a value.
/// </summary>
internal class ExhaustivenessValidator : SemanticValidatorBase
{
    public override string Name => "ExhaustivenessValidator";
    public override int Order => 405; // After ControlFlowValidator (400), before PropertyValidator (410)

    private SemanticContext _context = null!;
    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe21 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:22");
        orderProbe21.At(23);
        _context = context;
        orderProbe21.At(24);
        _logger = context.Logger;
        orderProbe21.At(25);
        _logger.LogDebug("Starting exhaustiveness validation");

        orderProbe21.At(27);
        var visitor = new MatchCollector();
        orderProbe21.At(28);
        visitor.Visit(module);

        orderProbe21.At(30);
        foreach (var matchStmt in visitor.MatchStatements)
        {
            CheckMatchStatementExhaustiveness(matchStmt);
        }

        orderProbe21.At(35);
        foreach (var matchExpr in visitor.MatchExpressions)
        {
            CheckMatchExpressionExhaustiveness(matchExpr);
        }
    }

    private void CheckMatchStatementExhaustiveness(MatchStatement matchStmt)
    {
        using var orderProbe41 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:42");
        orderProbe41.At(43);
        var scrutineeType = _context.SemanticInfo.GetExpressionType(matchStmt.Scrutinee);
        orderProbe41.At(44);
        if (scrutineeType == null || scrutineeType is UnknownType)
            return;

        orderProbe41.At(47);
        var casePairs = matchStmt.Cases.Select(c => (c.Pattern, c.Guard)).ToList();
        orderProbe41.At(48);
        var missingCases = GetMissingCases(scrutineeType, casePairs);
        orderProbe41.At(49);
        if (missingCases == null)
        {
            using var orderProbe49 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:50");
            // Non-finite type: warn if no arm is unconditionally exhaustive
            orderProbe49.At(52);
            if (!HasUnconditionallyExhaustiveArm(casePairs))
            {
                AddWarning(_context,
                    $"Match statement on non-finite type '{scrutineeType.GetDisplayName()}' has no wildcard or binding pattern to ensure exhaustiveness",
                    matchStmt.LineStart, matchStmt.ColumnStart,
                    code: DiagnosticCodes.Validation.NonExhaustiveMatch,
                    span: matchStmt.Span);
            }
            orderProbe49.At(60);
            return;
        }

        orderProbe41.At(63);
        if (missingCases.Count > 0)
        {
            using var orderProbe63 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:64");
            orderProbe63.At(65);
            var caseList = string.Join(", ", missingCases);
            orderProbe63.At(66);
            AddWarning(_context,
                $"Match statement is not exhaustive. Missing cases: {caseList}",
                matchStmt.LineStart, matchStmt.ColumnStart,
                code: DiagnosticCodes.Validation.NonExhaustiveMatch,
                span: matchStmt.Span);
        }
    }

    private void CheckMatchExpressionExhaustiveness(MatchExpression matchExpr)
    {
        using var orderProbe74 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:75");
        orderProbe74.At(76);
        var scrutineeType = _context.SemanticInfo.GetExpressionType(matchExpr.Scrutinee);
        orderProbe74.At(77);
        if (scrutineeType == null || scrutineeType is UnknownType)
            return;

        orderProbe74.At(80);
        var armPairs = matchExpr.Arms.Select(a => (a.Pattern, a.Guard)).ToList();
        orderProbe74.At(81);
        var missingCases = GetMissingCases(scrutineeType, armPairs);
        orderProbe74.At(82);
        if (missingCases == null)
        {
            using var orderProbe82 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:83");
            // Non-finite type: error if no arm is unconditionally exhaustive
            orderProbe82.At(85);
            if (!HasUnconditionallyExhaustiveArm(armPairs))
            {
                AddError(_context,
                    $"Match expression on non-finite type '{scrutineeType.GetDisplayName()}' must have a wildcard or binding pattern to ensure exhaustiveness",
                    matchExpr.LineStart, matchExpr.ColumnStart,
                    code: DiagnosticCodes.Validation.NonExhaustiveMatchExpression,
                    span: matchExpr.Span);
            }
            orderProbe82.At(93);
            return;
        }

        orderProbe74.At(96);
        if (missingCases.Count > 0)
        {
            using var orderProbe96 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:97");
            orderProbe96.At(98);
            var caseList = string.Join(", ", missingCases);
            orderProbe96.At(99);
            AddError(_context,
                $"Match expression is not exhaustive. Missing cases: {caseList}",
                matchExpr.LineStart, matchExpr.ColumnStart,
                code: DiagnosticCodes.Validation.NonExhaustiveMatchExpression,
                span: matchExpr.Span);
        }
    }

    /// <summary>
    /// Determines which cases are missing from a match over a finite type.
    /// Returns null if the scrutinee is not a finite type (enum, bool, union).
    /// Returns an empty list if the match is exhaustive.
    /// </summary>
    private List<string>? GetMissingCases(
        SemanticType scrutineeType,
        IEnumerable<(Pattern Pattern, Expression? Guard)> cases)
    {
        using var orderProbe114 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:115");
        // Get the set of all possible case names for this type
        orderProbe114.At(117);
        var allCases = ExhaustivenessHelper.GetFiniteTypeCases(scrutineeType);
        orderProbe114.At(118);
        if (allCases == null)
            return null; // Not a finite type

        var coveredCases = new HashSet<string>();
        orderProbe114.At(122);
        bool hasWildcard = false;

        orderProbe114.At(124);
        foreach (var (pattern, guard) in cases)
        {
            using var orderProbe124 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:125");
            // Guarded patterns are not considered exhaustive
            orderProbe124.At(127);
            if (guard != null)
                continue;

            orderProbe124.At(130);
            if (PatternCoversAll(pattern))
            {
                using var orderProbe130 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:131");
                orderProbe130.At(132);
                hasWildcard = true;
                orderProbe130.At(133);
                break;
            }

            orderProbe124.At(136);
            ExhaustivenessHelper.CollectCoveredCases(pattern, _context.SemanticInfo, coveredCases);
        }

        orderProbe114.At(139);
        if (hasWildcard)
            return new List<string>(); // Wildcard covers everything

        // The ONE reading of the covered set (a payload-total head covers every payload case),
        // rendered for the user (the concrete-payload sentinel shows as the payload type).
        return ExhaustivenessHelper.MissingCases(allCases, coveredCases)
            .Select(c => ExhaustivenessHelper.DescribeCase(scrutineeType, c))
            .ToList();
    }

    /// <summary>
    /// Returns true if a pattern unconditionally covers all values (wildcard or binding).
    /// </summary>
    private bool PatternCoversAll(Pattern pattern)
    {
        return ExhaustivenessHelper.IsIrrefutable(pattern, _context.SemanticInfo);
    }

    /// <summary>
    /// Returns true if at least one arm has an unconditionally exhaustive pattern
    /// (wildcard or binding) without a guard condition.
    /// </summary>
    private bool HasUnconditionallyExhaustiveArm(
        IEnumerable<(Pattern Pattern, Expression? Guard)> arms)
    {
        return arms.Any(a => a.Guard == null && PatternCoversAll(a.Pattern));
    }

    /// <summary>
    /// AstVisitor that collects all MatchStatement and MatchExpression nodes.
    /// </summary>
    private class MatchCollector : AstVisitor
    {
        public List<MatchStatement> MatchStatements { get; } = new();
        public List<MatchExpression> MatchExpressions { get; } = new();

        public override void VisitMatchStatement(MatchStatement node)
        {
            using var orderProbe175 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:176");
            orderProbe175.At(177);
            MatchStatements.Add(node);
            orderProbe175.At(178);
            DefaultVisit(node); // Continue traversal to find nested matches
        }

        public override void VisitMatchExpression(MatchExpression node)
        {
            using var orderProbe181 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExhaustivenessValidator.cs:182");
            orderProbe181.At(183);
            MatchExpressions.Add(node);
            orderProbe181.At(184);
            DefaultVisit(node); // Continue traversal to find nested matches
        }
    }
}
