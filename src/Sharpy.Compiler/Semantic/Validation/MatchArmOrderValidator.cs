using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

internal class MatchArmOrderValidator : SemanticValidatorBase
{
    public override string Name => "MatchArmOrderValidator";
    public override int Order => 406;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe12 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:13");
        orderProbe12.At(14);
        var visitor = new MatchCollector();
        orderProbe12.At(15);
        visitor.Visit(module);

        orderProbe12.At(17);
        foreach (var matchStmt in visitor.MatchStatements)
        {
            CheckArms(
                context,
                matchStmt.Cases.Select(c => (c.Pattern, c.Guard)).ToList());
        }

        orderProbe12.At(24);
        foreach (var matchExpr in visitor.MatchExpressions)
        {
            CheckArms(
                context,
                matchExpr.Arms.Select(a => (a.Pattern, a.Guard)).ToList());
        }
    }

    private void CheckArms(
        SemanticContext context,
        IReadOnlyList<(Pattern Pattern, Expression? Guard)> arms)
    {
        using var orderProbe34 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:35");
        orderProbe34.At(36);
        for (int i = 0; i < arms.Count - 1; i++)
        {
            using var orderProbe36 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:37");
            orderProbe36.At(38);
            var (pattern, guard) = arms[i];
            orderProbe36.At(39);
            if (guard != null)
                continue;
            orderProbe36.At(41);
            if (!ExhaustivenessHelper.IsIrrefutable(pattern, context.SemanticInfo))
                continue;

            // A class-pattern head — `case C():`, `case C(v):` or `case C(f=v):` — that is total over
            // the scrutinee, routed through the ONE classifier (DD9). Wildcard/binding totals are NOT
            // heads, so they fall through and are always reported below.
            orderProbe36.At(47);
            bool isTotalTypePattern = PatternHead.TryGet(pattern, out var totalHead)
                && context.SemanticInfo?.GetPatternCoverage(totalHead.Lodge) == PatternCoverage.Total;
            orderProbe36.At(49);
            if (isTotalTypePattern)
            {
                using var orderProbe49 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:50");
                orderProbe49.At(51);
                bool hasRefutableFollower = false;
                orderProbe49.At(52);
                for (int j = i + 1; j < arms.Count; j++)
                {
                    if (arms[j].Guard != null
                        || !ExhaustivenessHelper.IsIrrefutable(arms[j].Pattern, context.SemanticInfo))
                    {
                        using var orderProbe55 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:56");
                        orderProbe55.At(57);
                        hasRefutableFollower = true;
                        orderProbe55.At(58);
                        break;
                    }
                }
                orderProbe49.At(61);
                if (!hasRefutableFollower)
                    continue;
            }

            orderProbe36.At(65);
            var description = ExhaustivenessHelper.DescribeIrrefutable(pattern, context.SemanticInfo)
                ?? "pattern";
            orderProbe36.At(67);
            AddError(
                context,
                $"{description} makes remaining patterns unreachable",
                pattern.LineStart, pattern.ColumnStart,
                code: DiagnosticCodes.ValidationOverflow.IrrefutablePatternNotLast,
                span: pattern.Span);
        }

        // Type subsumption: an earlier UNGUARDED arm that matches every value of its recorded type
        // makes any later arm whose recorded type is contained in it unreachable (#1651 sibling,
        // #1672). Fully irrefutable patterns are reported by the loop above; this loop catches the
        // arm that is total only WITHIN its own type — `case int():` over an `object` scrutinee
        // subsumes a later `case 99:`, which reached the C# compiler as CS8120 behind SPY0908.
        //
        // Totality against the SCRUTINEE is deliberately not the gate: `case int():` over `object`
        // is not total, which is exactly why these arms went unreported. The requirement is that the
        // earlier pattern refutes on its TYPE ALONE (CoversItsRecordedType) — a literal or a
        // refutable sub-pattern also refutes on a value, and then the later arm stays reachable.
        orderProbe34.At(85);
        for (int i = 0; i < arms.Count - 1; i++)
        {
            using var orderProbe85 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:86");
            orderProbe85.At(87);
            var (pattern, guard) = arms[i];
            orderProbe85.At(88);
            if (guard != null)
                continue;
            orderProbe85.At(90);
            if (ExhaustivenessHelper.IsIrrefutable(pattern, context.SemanticInfo))
                continue;
            orderProbe85.At(92);
            if (!CoversItsRecordedType(pattern, context.SemanticInfo))
                continue;

            orderProbe85.At(95);
            var earlierType = GetPatternRecordedType(pattern, context.SemanticInfo);
            orderProbe85.At(96);
            if (earlierType == null)
                continue;

            orderProbe85.At(99);
            for (int j = i + 1; j < arms.Count; j++)
            {
                using var orderProbe99 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:100");
                orderProbe99.At(101);
                if (arms[j].Guard != null)
                    continue;
                orderProbe99.At(103);
                var laterType = SubsumedLaterType(earlierType, arms[j].Pattern, context.SemanticInfo);
                orderProbe99.At(104);
                if (laterType != null)
                {
                    using var orderProbe104 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:105");
                    orderProbe104.At(106);
                    var laterDescription = PatternHead.Unwrap(arms[j].Pattern) is OrPattern
                        ? "every alternative of this or-pattern"
                        : $"this '{laterType.GetDisplayName()}' pattern";
                    orderProbe104.At(109);
                    AddError(
                        context,
                        $"This arm is unreachable: an earlier arm matches every "
                        + $"'{earlierType.GetDisplayName()}', which covers "
                        + $"{laterDescription}. Move this arm before it, or "
                        + "guard the earlier arm",
                        arms[j].Pattern.LineStart, arms[j].Pattern.ColumnStart,
                        code: DiagnosticCodes.ValidationOverflow.IrrefutablePatternNotLast,
                        span: arms[j].Pattern.Span);
                }
            }
        }
    }

    /// <summary>
    /// The recorded type of the later arm when <paramref name="earlierType"/> subsumes it, else
    /// null. An <c>as</c> capture is transparent (<see cref="PatternHead.Unwrap"/> — the capture does
    /// not change what the arm matches, so <c>case 99 as n</c> is exactly as reachable as
    /// <c>case 99</c>); an or-pattern is subsumed only when EVERY alternative is (C# reports CS8120
    /// on the whole case, never on one redundant alternative), and reports its first alternative's
    /// type.
    /// </summary>
    private static SemanticType? SubsumedLaterType(
        SemanticType earlierType, Pattern later, SemanticInfo? info)
    {
        using var orderProbe132 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:133");
        orderProbe132.At(134);
        later = PatternHead.Unwrap(later);
        orderProbe132.At(135);
        if (later is OrPattern orPattern)
        {
            using var orderProbe135 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:136");
            orderProbe135.At(137);
            SemanticType? first = null;
            orderProbe135.At(138);
            foreach (var alternative in orPattern.Alternatives)
            {
                using var orderProbe138 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:139");
                orderProbe138.At(140);
                var alternativeType = SubsumedLaterType(earlierType, alternative, info);
                orderProbe138.At(141);
                if (alternativeType == null)
                    return null;
                orderProbe138.At(143);
                first ??= alternativeType;
            }
            orderProbe135.At(145);
            return first;
        }

        orderProbe132.At(148);
        var laterType = GetPatternRecordedType(later, info);
        orderProbe132.At(149);
        return TypeSubsumes(earlierType, laterType) ? laterType : null;
    }

    /// <summary>
    /// Whether the pattern matches EVERY value of the type recorded for it — i.e. its only ground
    /// for refusing a value is the type test itself.
    /// <para>
    /// This is the subsumption rule's left-hand side. <c>case int():</c> and <c>case int(n):</c>
    /// qualify (the sub-pattern binds, it does not filter), <c>case Box(a, b):</c> and
    /// <c>case Box(a=x):</c> qualify, and <c>case 99:</c>, <c>case int(99):</c>, <c>case Box(1, b):</c>
    /// and <c>case Box(a=1):</c> do NOT — each refutes on a value as well as on a type, so a later arm
    /// of the same type is still reachable. Every head spelling is one rule: a head covers its type
    /// when every sub-pattern (positional element OR property field value — D4) is total.
    /// </para>
    /// </summary>
    private static bool CoversItsRecordedType(Pattern pattern, SemanticInfo? info)
    {
        return PatternHead.TryGet(pattern, out var head)
            && head.SubPatterns.All(sp => ExhaustivenessHelper.IsTotal(sp, info));
    }

    /// <summary>
    /// The type the checker recorded for the pattern's type test — the head's tested type or a
    /// literal's type — read off the pattern under any <c>as</c> capture
    /// (<see cref="PatternHead.Unwrap"/>). Null for a pattern that does not test a type.
    /// </summary>
    private static SemanticType? GetPatternRecordedType(Pattern pattern, SemanticInfo? info)
    {
        using var orderProbe175 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:176");
        orderProbe175.At(177);
        pattern = PatternHead.Unwrap(pattern);
        orderProbe175.At(178);
        if (PatternHead.TryGet(pattern, out var head))
            return info?.GetPatternType(head.Lodge);
        orderProbe175.At(180);
        return pattern switch
        {
            LiteralPattern lp => info?.GetPatternType(lp),
            _ => null
        };
    }

    /// <summary>
    /// Whether every value the later arm can match is already matched by the earlier arm.
    /// <para>
    /// A pattern is a RUNTIME type test, so containment here is exact for a builtin: <c>case
    /// float():</c> does not match a boxed <c>int</c>, even though <c>int</c> is implicitly
    /// convertible to <c>float</c> and therefore assignable to it. Using assignability for that
    /// pair would refuse <c>case float(): … case 1:</c>, which runs and prints the literal's arm
    /// (verified against python3 3.12, which prints the same). Reference types keep assignability,
    /// which is where inheritance lives.
    /// </para>
    /// </summary>
    private static bool TypeSubsumes(SemanticType? earlierType, SemanticType? laterType)
    {
        using var orderProbe198 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:199");
        orderProbe198.At(200);
        if (earlierType == null || laterType == null)
            return false;
        orderProbe198.At(202);
        if (earlierType is UnknownType || laterType is UnknownType)
            return false;
        orderProbe198.At(204);
        if (earlierType is BuiltinType || laterType is BuiltinType)
            return earlierType.Equals(laterType);
        orderProbe198.At(206);
        return laterType.IsAssignableTo(earlierType);
    }

    private class MatchCollector : AstVisitor
    {
        public List<MatchStatement> MatchStatements { get; } = new();
        public List<MatchExpression> MatchExpressions { get; } = new();

        public override void VisitMatchStatement(MatchStatement node)
        {
            using var orderProbe214 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:215");
            orderProbe214.At(216);
            MatchStatements.Add(node);
            orderProbe214.At(217);
            DefaultVisit(node);
        }

        public override void VisitMatchExpression(MatchExpression node)
        {
            using var orderProbe220 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("MatchArmOrderValidator.cs:221");
            orderProbe220.At(222);
            MatchExpressions.Add(node);
            orderProbe220.At(223);
            DefaultVisit(node);
        }
    }
}
