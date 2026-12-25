using Sharpy.Compiler.Diagnostics;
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

    public override void Validate(Module module, SemanticContext context)
    {
        context.Logger.LogDebug("Starting exhaustiveness validation");
        var matches = module.FindDescendants(static node => node is MatchStatement or MatchExpression);

        foreach (var match in matches.OfType<MatchStatement>())
        {
            if (context.SemanticInfo.GetExpressionType(match.Scrutinee) is not { } type || type is UnknownType)
                continue;
            var gap = DescribeGap(
                context.SemanticInfo, type, match.Cases.Select(c => (c.Pattern, c.Guard)).ToList(),
                "Match statement", "has no wildcard or binding pattern");
            if (gap != null)
            {
                AddWarning(context, gap, match.LineStart, match.ColumnStart,
                    code: DiagnosticCodes.Validation.NonExhaustiveMatch, span: match.Span);
            }
        }

        foreach (var match in matches.OfType<MatchExpression>())
        {
            if (context.SemanticInfo.GetExpressionType(match.Scrutinee) is not { } type || type is UnknownType)
                continue;
            var gap = DescribeGap(
                context.SemanticInfo, type, match.Arms.Select(a => (a.Pattern, a.Guard)).ToList(),
                "Match expression", "must have a wildcard or binding pattern");
            if (gap != null)
            {
                AddError(context, gap, match.LineStart, match.ColumnStart,
                    code: DiagnosticCodes.Validation.NonExhaustiveMatchExpression, span: match.Span);
            }
        }
    }

    /// <summary>
    /// The diagnostic text for a match that does not cover its scrutinee, or null when it does: an unguarded
    /// total arm covers everything, else every case of a finite type (enum, bool, union) must be covered.
    /// Nothing is known of a scrutinee without a known type; the callers skip it before they list its arms.
    /// <paramref name="nonFiniteFault"/> is what <paramref name="subject"/> lacks over a non-finite type.
    /// </summary>
    private static string? DescribeGap(
        SemanticInfo semanticInfo, SemanticType scrutineeType, List<(Pattern Pattern, Expression? Guard)> arms,
        string subject, string nonFiniteFault)
    {
        foreach (var (pattern, guard) in arms)
        {
            if (guard == null && ExhaustivenessHelper.IsIrrefutable(pattern, semanticInfo))
                return null;
        }

        if (ExhaustivenessHelper.GetFiniteTypeCases(scrutineeType) is not { } allCases)
            return $"{subject} on non-finite type '{scrutineeType.GetDisplayName()}' {nonFiniteFault} to ensure exhaustiveness";

        var missing = ExhaustivenessHelper.MissingCases(
            allCases, ExhaustivenessHelper.CollectUnguardedCoveredCases(arms, semanticInfo));
        if (missing.Count == 0)
            return null;

        var caseList = string.Join(", ", missing.Select(c => ExhaustivenessHelper.DescribeCase(scrutineeType, c)));
        return $"{subject} is not exhaustive. Missing cases: {caseList}";
    }
}
