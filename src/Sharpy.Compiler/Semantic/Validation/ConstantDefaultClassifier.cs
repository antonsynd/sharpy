using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

internal enum EmittableConstantKind
{
    Literal,
    NegatedLiteral,
    FoldedOfAdmitted,
    ConstReference,
    EnumMember,
    NoneLiteral,
    NoneCall,
    TypeOf,
    ConditionalOfAdmitted,
    TupleLiteral,
    CaseConstructor,
    Collection,
    Comprehension,
    Call,
    Lambda,
    Other,
}

internal enum AdmissionTable
{
    ParameterDefault,
    LambdaParameterDefault,
    DecoratorArgument,

    /// <summary>
    /// A <c>const</c> declaration's initializer, at EVERY host — module body, function body, class
    /// field, struct field, nested-type field. One table, because the host does not change what C#
    /// admits in a <c>const</c> initializer (#1791).
    /// </summary>
    ConstInitializer,

    /// <summary>
    /// A <c>@dataclass</c> or <c>struct</c> field default (#1684, R-A): every kind
    /// <see cref="ParameterDefault"/> admits, PLUS the mutable-collection family — a list/dict/set
    /// literal, a <c>list()</c>/<c>dict()</c>/<c>set()</c> call, or a list/dict/set comprehension
    /// (<see cref="EmittableConstantKind.Collection"/> and
    /// <see cref="EmittableConstantKind.Comprehension"/>). Unlike a function parameter, where the
    /// default is a single value shared by every call, a field default of this shape is a
    /// per-instance initializer materialized in the synthesized constructor
    /// (<c>this.Field = arg ?? &lt;default expression&gt;</c>) — evaluating it fresh per instance is
    /// exactly Python's own dataclass semantics, never a C# default-parameter value.
    /// <see cref="ConstantPositionValidator"/> additionally refuses this family with
    /// <c>SPY0400</c> when the field's own type is nullable/Optional: the sentinel this lowering
    /// needs would collide with a caller who legitimately passes <c>None</c>. <c>SPY0400</c> stays
    /// reserved for a mutable-collection default at a FUNCTION parameter, which this table never
    /// admits any host to use.
    /// </summary>
    PerInstanceFieldDefault,

    /// <summary>
    /// An enum member's value (plan-777361 D8, #2432): a C# enum member's initializer, which takes a constant
    /// expression and nothing else (CS0133 for a non-constant).
    /// </summary>
    EnumMemberValue,
}

/// <summary>
/// ONE emittable-constant classifier for every constant position — def/lambda/__init__/dataclass
/// parameter defaults, decorator arguments, match-case constants and <c>const</c> initializers at
/// every host — with a per-site <see cref="AdmissionTable"/>. The classifier reads the SHAPE of the
/// expression; the two facts a shape cannot carry are supplied by the caller:
/// <list type="bullet">
/// <item><c>constResolver</c> — whether an <see cref="Identifier"/> names a constant the site may
/// read as a C# constant. Every same-file caller answers from the ONE fact
/// <see cref="ConstEligibility"/> computed ("a <c>const</c> whose own initializer is compile-time"),
/// so a chain of consts folds and a forward reference to a literal const folds too (C# resolves
/// const dependency order itself).</item>
/// <item><c>operatorLowersToConstant</c> — whether an operator node (<see cref="BinaryOp"/>, a
/// non-literal <see cref="UnaryOp"/>, <see cref="ConditionalExpression"/>) LOWERS to a C# constant
/// operator. <c>//</c>, <c>%</c>, float <c>**</c>, str <c>*</c> and ordinal string compares lower to
/// calls (<c>FloorDiv</c>, <c>FloorMod</c>, <c>Math.Pow</c>, <c>Repeat</c>, <c>CompareOrdinal</c>),
/// which C# refuses in a <c>const</c> initializer (CS0133) and in a parameter default (CS1736). A
/// caller holding the checker's recorded lowerings passes
/// <see cref="ConstEligibility.LowersToConstantExpression(Expression, SemanticInfo?)"/>; the
/// cross-module route, which has no recorded lowerings, passes the operand-type-independent
/// roster instead.</item>
/// </list>
/// </summary>
internal static class ConstantDefaultClassifier
{
    public static EmittableConstantKind Classify(
        Expression expr,
        Func<Identifier, bool>? constResolver = null,
        Func<Expression, bool>? operatorLowersToConstant = null,
        Func<MemberAccess, bool?>? memberConstResolver = null)
    {
        switch (expr)
        {
            case IntegerLiteral:
            case FloatLiteral:
            case StringLiteral:
            case BooleanLiteral:
                return EmittableConstantKind.Literal;

            case NoneLiteral:
                return EmittableConstantKind.NoneLiteral;

            case UnaryOp { Operator: UnaryOperator.Minus or UnaryOperator.Plus, Operand: IntegerLiteral or FloatLiteral }:
                return EmittableConstantKind.NegatedLiteral;

            case UnaryOp unary:
                {
                    using var orderProbe108 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:109");
                    orderProbe108.At(110);
                    if (operatorLowersToConstant != null && !operatorLowersToConstant(unary))
                        return EmittableConstantKind.Other;
                    orderProbe108.At(112);
                    var operandKind = Classify(unary.Operand, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe108.At(113);
                    return IsAdmittedForFolding(operandKind)
                        ? EmittableConstantKind.FoldedOfAdmitted
                        : EmittableConstantKind.Other;
                }

            case BinaryOp binary:
                {
                    using var orderProbe118 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:119");
                    orderProbe118.At(120);
                    if (operatorLowersToConstant != null && !operatorLowersToConstant(binary))
                        return EmittableConstantKind.Other;
                    orderProbe118.At(122);
                    var leftKind = Classify(binary.Left, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe118.At(123);
                    var rightKind = Classify(binary.Right, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe118.At(124);
                    return IsAdmittedForFolding(leftKind) && IsAdmittedForFolding(rightKind)
                        ? EmittableConstantKind.FoldedOfAdmitted
                        : EmittableConstantKind.Other;
                }

            case Parenthesized paren:
                return Classify(paren.Expression, constResolver, operatorLowersToConstant, memberConstResolver);

            // A chain is admitted when each link is (plan-777361 D8): every link lowers to a C# constant operator
            // (the operator hook, which reads the checker's recorded link lowerings) over operands that are
            // themselves admitted, so `1 < 2 < 3` is the constant `1 < 2 && 2 < 3` and `0 < 2 in [1, 2]` is not.
            case ComparisonChain chain:
                {
                    using var orderProbe135 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:136");
                    orderProbe135.At(137);
                    if (operatorLowersToConstant != null && !operatorLowersToConstant(chain))
                        return EmittableConstantKind.Other;
                    orderProbe135.At(139);
                    return chain.Operands.All(operand =>
                            IsAdmittedForFolding(Classify(operand, constResolver, operatorLowersToConstant, memberConstResolver)))
                        ? EmittableConstantKind.FoldedOfAdmitted
                        : EmittableConstantKind.Other;
                }

            case ConditionalExpression cond:
                {
                    using var orderProbe145 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:146");
                    orderProbe145.At(147);
                    if (operatorLowersToConstant != null && !operatorLowersToConstant(cond))
                        return EmittableConstantKind.Other;
                    orderProbe145.At(149);
                    var testKind = Classify(cond.Test, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe145.At(150);
                    var thenKind = Classify(cond.ThenValue, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe145.At(151);
                    var elseKind = Classify(cond.ElseValue, constResolver, operatorLowersToConstant, memberConstResolver);
                    orderProbe145.At(152);
                    return IsAdmittedForFolding(testKind)
                        && IsAdmittedForFolding(thenKind)
                        && IsAdmittedForFolding(elseKind)
                        ? EmittableConstantKind.ConditionalOfAdmitted
                        : EmittableConstantKind.Other;
                }

            case Identifier id:
                {
                    using var orderProbe159 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:160");
                    orderProbe159.At(161);
                    if (constResolver != null && constResolver(id))
                        return EmittableConstantKind.ConstReference;
                    orderProbe159.At(163);
                    return EmittableConstantKind.Other;
                }

            // A qualified constant: an enum member (`Color.RED`), a class const (`C.K`) or a
            // nested-type const (`Outer.Holder.K`). The chain must bottom out in an identifier —
            // C# resolves exactly that spelling in a constant position (#1791) — and, when it names
            // a `const`, that const's own fact decides. Without the second half a class const with a
            // call initializer was admitted by SHAPE and refused by Roslyn (CS1736 behind SPY0908).
            //
            // The member hook answers for every member the checker bound (plan-777361 D8): false for a bound
            // non-constant (a `@static` member, a module variable, a CLR static that is no literal), so the shape
            // rule keeps only what the checker did not bind.
            case MemberAccess member when RootsInIdentifier(member):
                return memberConstResolver?.Invoke(member) == false
                    ? EmittableConstantKind.Other
                    : EmittableConstantKind.EnumMember;

            case FunctionCall call:
                {
                    using var orderProbe180 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantDefaultClassifier.cs:181");
                    orderProbe180.At(182);
                    var callee = AstHelper.UnwrapParenthesized(call.Function);
                    orderProbe180.At(183);
                    if (callee is NoneLiteral && call.Arguments.Length == 0 && call.KeywordArguments.Length == 0)
                        return EmittableConstantKind.NoneCall;

                    orderProbe180.At(186);
                    if (callee is Identifier { Name: "type" } && call.Arguments.Length == 1 && call.KeywordArguments.Length == 0)
                        return EmittableConstantKind.TypeOf;

                    orderProbe180.At(189);
                    if (callee is Identifier fid && fid.Name is "Some" or "Ok" or "Err" && call.Arguments.Length == 1)
                        return EmittableConstantKind.CaseConstructor;

                    // list()/dict()/set() build the SAME mutable-collection shape a literal does
                    // (#1684, R-A) — the family AdmissionTable.PerInstanceFieldDefault admits for a
                    // dataclass/struct field default, and every other table refuses with the same
                    // MutableDefault steer a literal gets. An arbitrary call (any other callee) stays
                    // Call, refused everywhere per R-R.
                    orderProbe180.At(197);
                    if (callee is Identifier { Name: BuiltinNames.Set or BuiltinNames.List or BuiltinNames.Dict })
                        return EmittableConstantKind.Collection;

                    orderProbe180.At(200);
                    return EmittableConstantKind.Call;
                }

            case TupleLiteral:
                return EmittableConstantKind.TupleLiteral;

            case ListLiteral:
            case DictLiteral:
            case SetLiteral:
                return EmittableConstantKind.Collection;

            case GeneratorExpression:
            case ListComprehension:
            case SetComprehension:
            case DictComprehension:
            case DictSpreadComprehension:
                return EmittableConstantKind.Comprehension;

            case LambdaExpression:
                return EmittableConstantKind.Lambda;

            default:
                return EmittableConstantKind.Other;
        }
    }

    public static bool IsAdmitted(EmittableConstantKind kind, AdmissionTable table)
    {
        return table switch
        {
            AdmissionTable.ParameterDefault or AdmissionTable.LambdaParameterDefault => kind is
                EmittableConstantKind.Literal or
                EmittableConstantKind.NegatedLiteral or
                EmittableConstantKind.FoldedOfAdmitted or
                EmittableConstantKind.ConstReference or
                EmittableConstantKind.EnumMember or
                EmittableConstantKind.NoneLiteral or
                EmittableConstantKind.NoneCall or
                EmittableConstantKind.TypeOf or
                EmittableConstantKind.ConditionalOfAdmitted,

            // A C# attribute argument IS a constant expression, so this table admits exactly what a
            // const initializer does: a ConstReference whose own fact is true, a fold over admitted
            // operands, and a conditional over them (#1782). The emitter's
            // GenerateAttributeArgumentExpression prints an identifier through the ordinary read
            // route and a composition through ordinary expression emission (#1801); the two land
            // together, because admitting a shape the emitter cannot print turns a clean SPY0425
            // into an SPY0909.
            AdmissionTable.DecoratorArgument => kind is
                EmittableConstantKind.Literal or
                EmittableConstantKind.NegatedLiteral or
                EmittableConstantKind.NoneLiteral or
                EmittableConstantKind.EnumMember or
                EmittableConstantKind.TypeOf or
                EmittableConstantKind.ConstReference or
                EmittableConstantKind.FoldedOfAdmitted or
                EmittableConstantKind.ConditionalOfAdmitted,

            // An enum member's value (plan-777361 D8): C# admits a constant expression of the enum's underlying
            // type there and nothing else (CS0133), which is what a const initializer admits.
            AdmissionTable.ConstInitializer or AdmissionTable.EnumMemberValue => kind is
                EmittableConstantKind.Literal or
                EmittableConstantKind.NegatedLiteral or
                EmittableConstantKind.FoldedOfAdmitted or
                EmittableConstantKind.ConstReference or
                EmittableConstantKind.EnumMember or
                EmittableConstantKind.ConditionalOfAdmitted,

            // ParameterDefault's admitted kinds, PLUS the mutable-collection family (#1684, R-A) —
            // see the enum member's doc comment for why a field default may evaluate this shape
            // per instance where a function parameter default never may.
            AdmissionTable.PerInstanceFieldDefault => kind is
                EmittableConstantKind.Literal or
                EmittableConstantKind.NegatedLiteral or
                EmittableConstantKind.FoldedOfAdmitted or
                EmittableConstantKind.ConstReference or
                EmittableConstantKind.EnumMember or
                EmittableConstantKind.NoneLiteral or
                EmittableConstantKind.NoneCall or
                EmittableConstantKind.TypeOf or
                EmittableConstantKind.ConditionalOfAdmitted or
                EmittableConstantKind.Collection or
                EmittableConstantKind.Comprehension,

            _ => false,
        };
    }

    /// <summary>
    /// Whether a member-access chain bottoms out in a plain identifier, so its C# spelling is a
    /// qualified name rather than an expression with a runtime receiver.
    /// </summary>
    private static bool RootsInIdentifier(Expression expr) => expr switch
    {
        Identifier => true,
        MemberAccess member => RootsInIdentifier(member.Object),
        _ => false,
    };

    private static bool IsAdmittedForFolding(EmittableConstantKind kind) =>
        kind is EmittableConstantKind.Literal
            or EmittableConstantKind.NegatedLiteral
            or EmittableConstantKind.FoldedOfAdmitted
            or EmittableConstantKind.ConstReference
            or EmittableConstantKind.EnumMember
            or EmittableConstantKind.NoneLiteral
            or EmittableConstantKind.NoneCall
            or EmittableConstantKind.TypeOf
            or EmittableConstantKind.ConditionalOfAdmitted;
}
