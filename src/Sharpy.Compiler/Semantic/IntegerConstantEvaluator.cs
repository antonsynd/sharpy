using System.Numerics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Pure evaluation of constant integer literal expressions, shared by the type checker (which folds
/// constant integer exponentiation and reports overflow) and the lowering pass (which re-derives the
/// folded value into an <c>IrConstant</c>, E2 #1056). Contains no inference and no reflection — it
/// reads only the AST literal text — so it is safe to call from the lowering pass.
/// </summary>
internal static class IntegerConstantEvaluator
{
    /// <summary>
    /// Extracts a constant integer value (as <see cref="BigInteger"/>) from an expression, handling
    /// underscores, <c>0x</c>/<c>0o</c>/<c>0b</c> prefixes, unary <c>+</c>/<c>-</c>, parentheses, and
    /// <c>+</c>/<c>-</c>/<c>*</c>/<c>&lt;&lt;</c>/<c>&gt;&gt;</c> over constant-integer subtrees. Returns
    /// <c>false</c> for anything else — a name, a call, a division (a zero divisor is a runtime trap,
    /// not a constant), a shift by a negative count, or a float.
    /// <para>
    /// Arithmetic is exact <see cref="BigInteger"/>: this evaluator decides only <em>what the value
    /// is</em>, never whether it fits a type. Range decisions belong to the callers, which is what
    /// lets the type checker refuse an out-of-range constant (SPY0348) while the lowering pass emits
    /// an in-range one, both from the same numbers (#1234).
    /// </para>
    /// </summary>
    public static bool TryGetConstantInteger(Expression expr, out BigInteger value)
        => TryGetConstantInteger(expr, out value, resolver: null);

    /// <summary>
    /// Overload that accepts an optional <paramref name="resolver"/> for identifier-to-constant-value
    /// lookup. When non-null, an <see cref="Identifier"/> node consults the resolver before giving up,
    /// enabling <c>const LIMIT: int = 200</c> then <c>LIMIT + 1</c> to fold (#1460). The resolver is
    /// threaded through recursive calls so compound expressions over constants fold transitively.
    /// It receives the whole <see cref="Identifier"/> node, not just the name, because which symbol a
    /// spelling denotes depends on <see cref="Identifier.IsNameBacktickEscaped"/> (SPY0212's rule) —
    /// a name-keyed resolver answered a bare spelling from an escaped symbol, folding the WRONG
    /// symbol's value while the emitter bound the right one: an SPY0908 ICE.
    /// </summary>
    public static bool TryGetConstantInteger(
        Expression expr, out BigInteger value, Func<Identifier, BigInteger?>? resolver)
    {
        value = BigInteger.Zero;

        switch (expr)
        {
            case IntegerLiteral intLit:
                return Shared.IntegerLiteralClassifier.TryParseMagnitude(intLit.Value, out value)
                    && !(intLit.Value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && intLit.Value.Length > 2 && intLit.Value[2] >= '8');

            case Identifier id when resolver != null:
                {
                    var resolved = resolver(id);
                    if (resolved == null)
                        return false;
                    value = resolved.Value;
                    return true;
                }

            case Parenthesized paren:
                return TryGetConstantInteger(paren.Expression, out value, resolver);

            case UnaryOp { Operator: UnaryOperator.Plus } plus:
                return TryGetConstantInteger(plus.Operand, out value, resolver);

            case UnaryOp { Operator: UnaryOperator.Minus } minus:
                if (!TryGetConstantInteger(minus.Operand, out var magnitude, resolver))
                    return false;
                value = -magnitude;
                return true;

            case BinaryOp
            {
                Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply
                    or BinaryOperator.LeftShift or BinaryOperator.RightShift
            } binary:
                if (!TryGetConstantInteger(binary.Left, out var left, resolver)
                    || !TryGetConstantInteger(binary.Right, out var right, resolver))
                {
                    return false;
                }
                if (binary.Operator is BinaryOperator.LeftShift or BinaryOperator.RightShift)
                {
                    if (right < 0)
                    {
                        value = default;
                        return false;
                    }
                    value = binary.Operator == BinaryOperator.LeftShift
                        ? left << (int)right
                        : left >> (int)right;
                    return true;
                }
                value = binary.Operator switch
                {
                    BinaryOperator.Add => left + right,
                    BinaryOperator.Subtract => left - right,
                    _ => left * right
                };
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// The #1460 declaration-time fold gate of ModuleLoader's export extraction: the declared type
    /// must be a signed or unsigned integer primitive AND the initializer must fold. Returns null
    /// otherwise. Deliberately resolver-less, because ModuleLoader lacks a symbol table. It is NOT
    /// shared with the own-module view of the same fact (<see cref="VariableSymbol.ConstantValue"/>):
    /// TypeChecker.TryFoldConstantValue and <see cref="ConstEligibility"/> make the same type test and
    /// fold with resolvers of their own, for chained const references (#1601), so a change of the rule
    /// has to be made in all three.
    /// </summary>
    public static BigInteger? TryFoldConstDeclaration(SemanticType declaredType, Expression? initializer)
    {
        if (initializer == null || !Registry.PrimitiveCatalog.IsInteger(declaredType))
            return null;

        return TryGetConstantInteger(initializer, out var folded) ? folded : null;
    }
}
