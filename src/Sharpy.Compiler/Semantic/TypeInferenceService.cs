using System.Collections.Immutable;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Service for inferring result types from operations.
/// This service focuses purely on type inference - it does NOT validate or report errors.
///
/// The service extracts type inference logic that was previously embedded in validators.
/// Validators should use this service for type inference and handle error reporting separately.
/// </summary>
/// <remarks>
/// <para>
/// Design notes:
/// - All methods return nullable types (null means "cannot infer")
/// - Methods do NOT report errors (validation responsibility is separate)
/// - Results are cached for performance (operator results are highly repetitive)
/// </para>
/// <para>
/// <b>Threading:</b> Not thread-safe. Caches use <see cref="Dictionary{TKey,TValue}"/>.
/// Each <see cref="TypeChecker"/> creates its own instance, so concurrent access does not
/// arise in practice.
/// </para>
/// <para>
/// <b>To make thread-safe:</b> Replace <c>_binaryOpCache</c> and <c>_unaryOpCache</c>
/// with <see cref="System.Collections.Concurrent.ConcurrentDictionary{TKey,TValue}"/>.
/// </para>
/// </remarks>
[NotThreadSafe(Reason = "Uses non-concurrent Dictionary caches; create per-compilation instance")]
internal class TypeInferenceService
{
    private readonly SymbolTable _symbolTable;
    private readonly ClrMemberCache _clrMemberCache;
    private readonly Lazy<ClrTypeBridge> _clrTypeMapper = new(() => new ClrTypeBridge());

    /// <summary>
    /// Deterministic overload resolver for binary operator dunders and <c>__getitem__</c> (self + one
    /// argument), injected by the <see cref="TypeChecker"/> host so Engine B routes through the shared
    /// <c>TypeChecker.ResolveOverloadCore</c> betterness core — order-independent, specificity-based —
    /// instead of an ad-hoc first-match scan (#975). Null only for a standalone service with no host
    /// (unit tests that never reach the multi-overload path).
    /// </summary>
    internal Func<IReadOnlyList<FunctionSymbol>, SemanticType, SemanticType?, FunctionSymbol?>? DeterministicBinaryOverloadResolver { get; set; }

    /// <summary>
    /// Argument-binding assignability (<c>TypeChecker.IsArgumentAssignable</c>), injected by the
    /// <see cref="TypeChecker"/> host so the operand of a lone operator overload is judged by the ONE
    /// implementation of the relation — the one that knows about generic variance, CLR provenance,
    /// string-backed enums and delegate shapes (#1311). A second implementation here would be the
    /// parallel-site drift the codebase keeps paying for (#1145).
    /// <para>
    /// Null for a standalone service with no host (unit tests, alternate construction). Unset means
    /// "no opinion available", and <see cref="AcceptsArgument"/> is then permissive — the operand
    /// check can only ever narrow what resolution accepts, so losing it must lose diagnostics, never
    /// produce refusals.
    /// </para>
    /// </summary>
    internal Func<SemanticType, SemanticType, bool>? OperandAssignability { get; set; }

    /// <summary>
    /// The CLR types this compilation may see — a generic recorded only by its CLR origin name
    /// resolves against it, never against the process's loaded set (#2250). Set by the owning
    /// TypeChecker from its registry.
    /// </summary>
    internal Discovery.AssemblyVisibility Visibility { get; set; } = Discovery.AssemblyVisibility.FrameworkOnly;

    // Caches for performance (not thread-safe)
    private readonly Dictionary<(SemanticType, BinaryOperator, SemanticType), SemanticType?> _binaryOpCache = new();
    private readonly Dictionary<(UnaryOperator, SemanticType), SemanticType?> _unaryOpCache = new();

    public TypeInferenceService(SymbolTable symbolTable, ClrMemberCache? clrMemberCache = null)
    {
        _symbolTable = symbolTable;
        _clrMemberCache = clrMemberCache ?? new ClrMemberCache();
    }

    #region Binary Operations

    /// <summary>
    /// Infers the result type of a binary operation.
    /// Returns null if the operation is not supported for the given types.
    /// </summary>
    public SemanticType? InferBinaryOpType(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // Check cache first
        var cacheKey = (left, op, right);
        if (_binaryOpCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var result = InferBinaryOpTypeUncached(op, left, right);
        _binaryOpCache[cacheKey] = result;
        return result;
    }

    /// <summary>
    /// Determines how codegen should emit an equality operation (<c>==</c>/<c>!=</c>) on the
    /// given operand types. Returns an <c>EqualsCall*</c> lowering for tuples and for CLR types
    /// resolved via the Equals fallback (see <see cref="IsClrEqualsFallback"/>); otherwise
    /// <see cref="BinaryOpLowering.NativeOperator"/>. The instance-vs-static Equals choice is
    /// decided here (value types use the instance call to avoid boxing; reference types use the
    /// null-safe static call) so the emitter never has to re-derive it from the operand types.
    /// </summary>
    internal BinaryOpLowering GetBinaryOpLowering(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // `x == None` / `x != None` on a CLR reference type — bare, narrowed, or `T | None` — is the
        // native `x == (T?)null`, which runs T's `operator ==` (#2238, ruling R-ES; the typed null is
        // ClrReferenceNoneComparandSlot). Decided before the
        // #901 null pattern below, which would skip the operator it names.
        if (IsClrReferenceNoneEquality(op, left, right))
            return BinaryOpLowering.NativeOperator;

        // `x == None` / `x != None` on any other reference-semantics type lowers to a C# null pattern
        // check (`x is null` / `x is not null`), bypassing any overloaded operator (#901).
        if (IsNoneReferenceEquality(op, left, right))
            return BinaryOpLowering.NoneCheck;

        if (left is TypeParameterType || right is TypeParameterType)
            return BinaryOpLowering.EqualityComparerDefault;

        // `==` / `!=` between two DIFFERENT enum types that are not both string-backed (#2670, owner
        // ruling 2026-11-12: False, as CPython's plain `Enum`): C# has no operator for two unrelated
        // enums (CS0019). The null-safe static Equals evaluates both operands once and answers False
        // for members of different enums. Two string-backed enums keep the native operator, which
        // binds `string == string` through each enum's implicit conversion: they compare as their
        // backing strings, as CPython's `StrEnum` does (owner ruling 2026-11-17).
        if (IsCrossEnumEquality(op, left, right))
            return BinaryOpLowering.EqualsCallStatic;

        if (IsTupleEquality(op, left, right) || IsClrEqualsFallback(op, left, right))
        {
            // Value types (tuples, structs) use left.Equals(right) to avoid boxing; reference types
            // use the null-safe object.Equals(left, right). Misclassifying a reference type as a
            // value type would lose null-safety, so only definitive value types take the instance path.
            var useInstance = left is TupleType
                || left.IsValueType
                || (left.ClrType?.IsValueType ?? false);
            return useInstance ? BinaryOpLowering.EqualsCallInstance : BinaryOpLowering.EqualsCallStatic;
        }

        return BinaryOpLowering.NativeOperator;
    }

    /// <summary>
    /// True when <c>==</c>/<c>!=</c> compares members of two DIFFERENT enum types, either operand
    /// possibly <c>E | None</c> (#2670). Inference admits every enum pair (<see cref="IsEnumType"/>
    /// on both sides); this is the part of that set the native operator cannot answer as CPython
    /// does: two int-backed enums (CS0019) and an int-backed against a string-backed one (CS0019),
    /// each False as plain <c>Enum</c> members of different classes are. Two string-backed enums are
    /// NOT in the set: the spec maps them to CPython's <c>StrEnum</c>, whose members compare as their
    /// strings (<c>Tone.A == Mood.A</c> is True for equal values), and the native operator binds
    /// <c>string == string</c> through the implicit conversion, the answer the same-enum pair and
    /// <c>Tone.A == "a"</c> already get (owner ruling 2026-11-17). Erring toward "different" on
    /// the rest is safe — <c>object.Equals</c> on two members of the SAME enum is still their
    /// equality — but it boxes, so "same" is asked of
    /// <see cref="TypeHierarchyService.IsSameEnumDeclaration"/>: import clones and the two symbols
    /// of one CLR enum (an imported name against a CLR member's type) are one enum and keep the
    /// native operator, as does an operand whose symbol cannot be found.
    /// </summary>
    private bool IsCrossEnumEquality(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (op is not (BinaryOperator.Equal or BinaryOperator.NotEqual))
            return false;

        return EnumSymbolOf(UnwrapNullable(left)) is { } leftEnum
            && EnumSymbolOf(UnwrapNullable(right)) is { } rightEnum
            && !(leftEnum.IsStringEnum && rightEnum.IsStringEnum)
            && !TypeHierarchyService.IsSameEnumDeclaration(leftEnum, rightEnum);
    }

    /// <summary>The enum <paramref name="type"/> names, by the same two routes as <see cref="IsEnumType"/>, or null.</summary>
    private TypeSymbol? EnumSymbolOf(SemanticType type)
    {
        if (TypeChecker.OperandView(type) is not UserDefinedType udt)
            return null;

        var symbol = udt.Symbol ?? (udt.Name != null ? _symbolTable.Lookup(udt.Name) as TypeSymbol : null);
        return symbol is { TypeKind: TypeKind.Enum } ? symbol : null;
    }

    private SemanticType? InferBinaryOpTypeUncached(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // Handle special operators that don't use dunder methods
        switch (op)
        {
            case BinaryOperator.And:
            case BinaryOperator.Or:
            case BinaryOperator.Is:
            case BinaryOperator.IsNot:
                return SemanticType.Bool;

            case BinaryOperator.In:
            case BinaryOperator.NotIn:
                // Membership test returns bool (validation is separate)
                return SemanticType.Bool;

            case BinaryOperator.NullCoalesce:
                return InferNullCoalesceType(left, right);
        }

        // `x == None` / `x != None` on a CLR reference type is admitted on EVERY operand — declared
        // `T`, narrowed, or `T | None` — and runs T's `operator ==` (#2238, ruling R-ES; R-EJ: `is None`
        // is the reference check, `==` runs the operator). Decided BEFORE the #901 null check below
        // and before the CLR operator lookup, which would otherwise bind the None literal to an
        // `op_Equality` formal; the nullable unwrap below would re-ask the question of the bare T.
        if (IsClrReferenceNoneEquality(op, left, right))
            return SemanticType.Bool;

        // `x == None` / `x != None` against a reference-semantics type (#901): Python's
        // `obj == None` falls back to identity (→ False for a live object), so we treat it as
        // a null check that yields Bool. Codegen lowers it to a C# null pattern (NoneCheck).
        // Non-nullable value types keep SPY0222 (statically always-False — almost surely a bug).
        // NullableType/OptionalType have their own paths and are intentionally excluded here.
        if (IsNoneReferenceEquality(op, left, right))
            return SemanticType.Bool;

        // C# NullableType (T?, the loose interop form) supports comparison/equality operators
        // via C#'s lifted operators — `int? == int` is valid and yields bool (#947). Resolve
        // the operator against the underlying types; only comparisons are relaxed (arithmetic on
        // possibly-null operands is intentionally not enabled here). OptionalType (Sharpy T?, the
        // strict tagged union) is deliberately excluded — it must be narrowed/unwrapped first.
        if (IsComparisonOperator(op) && (left is NullableType || right is NullableType))
        {
            var nullableResult = InferBinaryOpType(op, UnwrapNullable(left), UnwrapNullable(right));
            if (nullableResult != null)
                return nullableResult;
        }

        // Try builtin types first
        var builtinResult = TryInferBuiltinBinaryOp(op, left, right);
        if (builtinResult != null)
            return builtinResult;

        // Try type parameter constraints (e.g., T: IComparable allows comparison)
        var typeParamResult = TryInferTypeParameterBinaryOp(op, left, right);
        if (typeParamResult != null)
            return typeParamResult;

        // Enum types support comparison operators natively (backed by integers in C#)
        if (IsEnumType(left, _symbolTable) && IsEnumType(right, _symbolTable))
        {
            if (op is BinaryOperator.Equal or BinaryOperator.NotEqual
                or BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
                or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual)
                return SemanticType.Bool;
        }

        // Tuple equality: (a, b) == (c, d) when both are tuples of equal arity whose
        // element pairs each support equality. Lowers to a structural Equals() call.
        var tupleResult = TryInferTupleBinaryOp(op, left, right);
        if (tupleResult != null)
            return tupleResult;

        // Try user-defined types
        var userResult = TryInferUserDefinedBinaryOp(op, left, right);
        if (userResult != null)
            return userResult;

        // Try CLR operators
        var clrResult = TryInferClrBinaryOp(op, left, right);
        if (clrResult != null)
            return clrResult;

        // Operators with no native C# operator (currently only `@`, PEP 465 matrix
        // multiplication) dispatch to a named CLR instance method resolved from the dunder
        // (__matmul__ -> MatMul). Serves stdlib CLR types such as numpy's NdArray; user
        // types are already handled above by TryInferUserDefinedBinaryOp.
        var namedMethodResult = TryInferNamedInstanceMethodBinaryOp(op, left, right);
        if (namedMethodResult != null)
            return namedMethodResult;

        return null;
    }

    /// <summary>
    /// Resolves a binary operator that has no native C# operator by dispatching to a named
    /// instance method derived from the operator's dunder (e.g. <c>__matmul__</c> →
    /// <c>MatMul(other)</c>). Only operators that lack a C# operator mapping reach this path;
    /// operators with a native operator (<c>+</c>, <c>==</c>, …) are served by
    /// <see cref="TryInferClrBinaryOp"/> and are excluded here so equality/arithmetic are
    /// never redirected to an unrelated method.
    /// </summary>
    private SemanticType? TryInferNamedInstanceMethodBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // Native-operator operators keep their C# operator path; only operator-less ones (@) apply.
        if (BinaryOperatorToClrMethod(op) != null)
            return null;

        var dunder = BinaryOperatorToDunder(op);
        if (dunder == null)
            return null;

        var methodName = DunderNameMapping.GetCSharpName(dunder);
        if (methodName == null)
            return null;

        var leftClrType = GetClrType(left);
        if (leftClrType == null)
            return null;

        var rightClrType = GetClrType(right);
        foreach (var method in leftClrType.GetMethods(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (method.Name != methodName)
                continue;

            var parameters = method.GetParameters();
            if (parameters.Length != 1)
                continue;

            if (rightClrType != null && !parameters[0].ParameterType.IsAssignableFrom(rightClrType))
                continue;

            return _clrTypeMapper.Value.MapReturnType(method);
        }

        return null;
    }

    private SemanticType? InferNullCoalesceType(SemanticType left, SemanticType right)
    {
        if (left is NullableType nullableLeft)
        {
            var leftNonNullable = nullableLeft.UnderlyingType;
            if (right.IsAssignableTo(leftNonNullable))
            {
                // If right is nullable, result is nullable, otherwise non-nullable
                return right is NullableType ? left : leftNonNullable;
            }
            // Right may also be nullable/optional with compatible underlying type
            if (right is NullableType nullableRight && nullableRight.UnderlyingType.IsAssignableTo(leftNonNullable))
                return left;
            if (right is OptionalType optionalRight && optionalRight.UnderlyingType.IsAssignableTo(leftNonNullable))
                return left;
            return null; // Invalid - right not assignable
        }

        if (left is OptionalType optionalLeft)
        {
            var leftNonOptional = optionalLeft.UnderlyingType;
            if (right.IsAssignableTo(leftNonOptional))
            {
                return right is NullableType or OptionalType ? left : leftNonOptional;
            }
            // Right may also be nullable/optional with compatible underlying type
            if (right is NullableType nullableRight2 && nullableRight2.UnderlyingType.IsAssignableTo(leftNonOptional))
                return left;
            if (right is OptionalType optionalRight2 && optionalRight2.UnderlyingType.IsAssignableTo(leftNonOptional))
                return left;
            return null; // Invalid - right not assignable
        }

        return null; // Invalid - left must be nullable/optional
    }

    private SemanticType? TryInferBuiltinBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // #1766: a LiteralString is a str at every value-use route.
        left = TypeChecker.OperandView(left);
        right = TypeChecker.OperandView(right);

        // Shift operators: result type = promoted left operand alone; the count (right)
        // must be an integer but does not widen the result (#1315).
        if (TypeUtils.IsInteger(left) && TypeUtils.IsInteger(right)
            && op is BinaryOperator.LeftShift or BinaryOperator.RightShift)
        {
            return InferNumericResultType(left, left);
        }

        // Bitwise operators (non-shift): promote both operands
        if (TypeUtils.IsInteger(left) && TypeUtils.IsInteger(right))
        {
            var bitwiseResult = op switch
            {
                BinaryOperator.BitwiseAnd or
                BinaryOperator.BitwiseOr or
                BinaryOperator.BitwiseXor => InferNumericResultType(left, right),
                _ => (SemanticType?)null
            };

            if (bitwiseResult != null)
                return bitwiseResult;
        }

        // Numeric types (includes integers for arithmetic operations)
        if (TypeUtils.IsNumeric(left) && TypeUtils.IsNumeric(right))
        {
            return op switch
            {
                BinaryOperator.Add or
                BinaryOperator.Subtract or
                BinaryOperator.Multiply => InferNumericResultType(left, right),

                // `//` and `%` are lowered to Builtins.FloorDiv/FloorMod CALLS, so their result
                // is the return type of the overload C# binds — not the promotion of the operand
                // types (#1666).
                BinaryOperator.FloorDivide or
                BinaryOperator.Modulo => ApplyFlooredCallWidth(InferNumericResultType(left, right)),

                // Division: any decimal operand defers to promotion, everything else is
                // float64 (Python semantics). Promotion answers decimal for decimal ⊗ decimal
                // and decimal ⊗ integer (the spec's "decimal + any integer -> decimal" row),
                // and null for decimal ⊗ float — which falls through to SPY0222, the same
                // rejection the other arithmetic operators give that pair. Returning float64
                // for a decimal operand would contradict the emitted native decimal `/`
                // (CS0266/CS0019 -> SPY0908) (#1188).
                // A float32 promotion (any float32, no float64/decimal) divides in float32 — the
                // spec table's row, and what the native C# `/` the emitter prints computes (#2189).
                BinaryOperator.Divide => PrimitiveCatalog.IsDecimal(left) || PrimitiveCatalog.IsDecimal(right)
                    ? InferNumericResultType(left, right)
                    : IsFloat32Arithmetic(left, right) ? SemanticType.Float32 : SemanticType.Double,

                // Power: integer ** integer => the IntegerPowerRules width, float32 promotion =>
                // float32 (#2189), any other float => float64
                BinaryOperator.Power => InferPowerResultType(left, right),

                BinaryOperator.Equal or
                BinaryOperator.NotEqual or
                BinaryOperator.LessThan or
                BinaryOperator.LessThanOrEqual or
                BinaryOperator.GreaterThan or
                BinaryOperator.GreaterThanOrEqual => InferNumericResultType(left, right) != null ? SemanticType.Bool : null,

                _ => null
            };
        }

        // String operations
        if (left == SemanticType.Str && right == SemanticType.Str)
        {
            return op switch
            {
                BinaryOperator.Add => SemanticType.Str,
                BinaryOperator.Equal or BinaryOperator.NotEqual or
                BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual or
                BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual => SemanticType.Bool,
                _ => null
            };
        }

        // String repetition: str * int or int * str
        if (op == BinaryOperator.Multiply)
        {
            if ((left == SemanticType.Str && TypeUtils.IsInteger(right)) ||
                (TypeUtils.IsInteger(left) && right == SemanticType.Str))
                return SemanticType.Str;
        }

        // Bytes operations: concatenation, repetition, equality, comparison
        if (left is UserDefinedType { Name: BuiltinNames.Bytes } leftBytes)
        {
            if (right is UserDefinedType { Name: BuiltinNames.Bytes })
            {
                var result = op switch
                {
                    BinaryOperator.Add => leftBytes,
                    BinaryOperator.Equal or BinaryOperator.NotEqual
                        or BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
                        or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual => SemanticType.Bool,
                    _ => (SemanticType?)null
                };
                if (result != null)
                    return result;
            }
            if (op == BinaryOperator.Multiply && TypeUtils.IsInteger(right))
                return leftBytes;
        }

        // Bytes repetition: int * bytes
        if (op == BinaryOperator.Multiply && TypeUtils.IsInteger(left) &&
            right is UserDefinedType { Name: BuiltinNames.Bytes })
        {
            return right;
        }

        // List concatenation
        if (left is GenericType { Name: BuiltinNames.List } leftList &&
            right is GenericType { Name: BuiltinNames.List } rightList)
        {
            if (op == BinaryOperator.Add)
            {
                return InferListConcatType(leftList, rightList);
            }
            if (op == BinaryOperator.Equal || op == BinaryOperator.NotEqual)
            {
                return SemanticType.Bool;
            }
        }

        // Equality for identical types
        if ((op == BinaryOperator.Equal || op == BinaryOperator.NotEqual) && left.Equals(right))
        {
            return SemanticType.Bool;
        }

        return null;
    }

    /// <summary>
    /// Infers the result of an equality operation on two tuple types. Returns
    /// <see cref="SemanticType.Bool"/> when <paramref name="op"/> is <c>==</c>/<c>!=</c>,
    /// both operands are tuples of equal arity, and every element pair itself supports
    /// equality (checked recursively). Returns null otherwise so SPY0222 still fires for
    /// mismatched-arity or incomparable tuples.
    /// </summary>
    private SemanticType? TryInferTupleBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        return IsTupleEquality(op, left, right) ? SemanticType.Bool : null;
    }

    /// <summary>
    /// Returns true when <paramref name="op"/> is an equality operator and both operands are
    /// tuples of equal arity whose element pairs each support equality. Used both for type
    /// inference and to decide the <c>EqualsCall*</c> codegen strategy.
    /// </summary>
    private bool IsTupleEquality(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (op is not (BinaryOperator.Equal or BinaryOperator.NotEqual))
            return false;

        if (left is not TupleType leftTuple || right is not TupleType rightTuple)
            return false;

        if (leftTuple.ElementTypes.Count != rightTuple.ElementTypes.Count)
            return false;

        for (int i = 0; i < leftTuple.ElementTypes.Count; i++)
        {
            // Each element pair must itself support equality (recursively).
            if (InferBinaryOpType(BinaryOperator.Equal, leftTuple.ElementTypes[i], rightTuple.ElementTypes[i]) == null)
                return false;
        }

        return true;
    }

    private SemanticType? InferListConcatType(GenericType leftList, GenericType rightList)
    {
        if (leftList.TypeArguments.Count > 0 && rightList.TypeArguments.Count > 0)
        {
            var leftElem = leftList.TypeArguments[0];
            var rightElem = rightList.TypeArguments[0];

            if (leftElem.Equals(rightElem))
                return leftList;
            return null; // Element types don't match
        }

        if (leftList.TypeArguments.Count == 0 && rightList.TypeArguments.Count == 0)
            return new GenericType { Name = BuiltinNames.List };

        if (leftList.TypeArguments.Count == 0)
            return rightList;

        return leftList;
    }

    private SemanticType? TryInferTypeParameterBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        // Check if either operand is a type parameter
        var typeParam = left as TypeParameterType ?? right as TypeParameterType;
        if (typeParam == null)
            return null;

        // Equality operators are always allowed (all .NET types support equality)
        if (op == BinaryOperator.Equal || op == BinaryOperator.NotEqual)
            return SemanticType.Bool;

        // Comparison operators require IComparable constraint
        if (op is BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
            or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual)
        {
            if (HasComparableConstraint(typeParam.Constraints))
                return SemanticType.Bool;
        }

        return null;
    }

    private static bool HasComparableConstraint(ImmutableArray<ConstraintClause> constraints)
    {
        foreach (var constraint in constraints)
        {
            if (constraint is TypeConstraint typeConstraint)
            {
                // Check if the constraint type name contains "Comparable"
                // This covers IComparable, IComparable[T], System.IComparable, etc.
                var typeName = typeConstraint.Type.Name;
                if (typeName.Contains("Comparable", StringComparison.Ordinal))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The type symbol an operator dunder is looked up ON, for an operand type. Null when the
    /// operand is not a user-declared type (a builtin, an Optional, a tuple — those resolve on
    /// their own paths).
    /// </summary>
    internal static TypeSymbol? OperatorReceiverSymbol(SemanticType type) => type switch
    {
        UserDefinedType udt => udt.Symbol,
        GenericType gt => gt.GenericDefinition,
        _ => null
    };

    /// <summary>
    /// Every overload of <paramref name="dunderName"/> visible on <paramref name="typeSymbol"/> —
    /// its own and its base chain's, most-derived first. The ONE operator-dunder lookup: selection,
    /// the operand slot (<see cref="ResolveOperatorOperandSlot"/>), the equality complement and the
    /// reflected arm all range over the same set, so an inherited dunder cannot be visible to one
    /// and invisible to another.
    /// <para>
    /// <c>TypeSymbol.OperatorMethods</c> holds the type's OWN declarations only, so before this the
    /// operator seam saw nothing on a derived class: <c>class B</c> with <c>__eq__(self, other: str)</c>
    /// and <c>class D(B)</c> refused <c>d == "a"</c> with SPY0222 while python3 dispatched and the
    /// synthesized C# <c>operator ==(B, string)</c> already bound for a <c>D</c> receiver (#1719,
    /// RULED 2026-09-07 "walk the base chain"). Overloads are keyed by their operand type's
    /// <see cref="SemanticType.CanonicalKey"/> so a derived override shadows the base declaration it
    /// re-declares instead of joining it as a rival candidate.
    /// </para>
    /// </summary>
    internal static List<FunctionSymbol> CollectOperatorOverloads(TypeSymbol typeSymbol, string dunderName)
    {
        var result = new List<FunctionSymbol>();
        var seenOperandKeys = new HashSet<string>(StringComparer.Ordinal);

        void AddFrom(TypeSymbol source)
        {
            if (!source.OperatorMethods.TryGetValue(dunderName, out var methods))
                return;

            foreach (var method in methods)
            {
                var operandType = method.Parameters.Count >= 2 ? method.Parameters[^1].Type : null;
                var key = operandType?.CanonicalKey ?? $"<arity:{method.Parameters.Count}>";
                if (seenOperandKeys.Add(key))
                    result.Add(method);
            }
        }

        AddFrom(typeSymbol);
        foreach (var baseType in TypeHierarchyService.GetAllBaseTypes(typeSymbol))
            AddFrom(baseType);

        return result;
    }

    private SemanticType? TryInferUserDefinedBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        var dunderName = BinaryOperatorToDunder(op);
        if (dunderName == null)
            return null;

        TypeSymbol? typeSymbol = OperatorReceiverSymbol(left);

        if (typeSymbol != null)
        {
            // Try direct operator — own declarations AND the base chain (#1719).
            var methods = CollectOperatorOverloads(typeSymbol, dunderName);
            if (methods.Count > 0)
            {
                var bestOverload = FindBestOverload(methods, right, left);
                if (bestOverload != null)
                {
                    if (left is GenericType leftGeneric && !IsComparisonOperator(op))
                    {
                        if (bestOverload.ReturnType == SemanticType.Object)
                            return left;
                        if (bestOverload.ReturnType is GenericType retGeneric
                            && retGeneric.Name == leftGeneric.Name
                            && retGeneric.TypeArguments.Any(a => a is TypeParameterType))
                            return left;
                    }
                    // Close the selected overload's OPEN return type at the receiver's arguments, so a
                    // CLR operator whose result is a DIFFERENT generic than the receiver
                    // (`dict.keys() | keys()` -> `set[T0]`) is typed `set[str]`, not the open `set[T0]`
                    // the resolver returns — matching what the CLR fallback produces (#1395).
                    return CloseOverReceiver(bestOverload.ReturnType, left);
                }
            }

            // Try equality complement synthesis
            var complementResult = TryInferEqualityComplement(op, typeSymbol, right, left);
            if (complementResult != null)
                return complementResult;
        }

        // Reflected (#1719): no dunder on the left operand's type applies, but the right operand's
        // type declares (or inherits) the reflected one — python3's `1 == d` is `d.__eq__(1)` and
        // `1 < d` is `d.__gt__(1)`. The emitter swaps the operands from the ReflectedOperands tag.
        if (SelectReflectedComparison(op, left, right) != null)
            return SemanticType.Bool;

        return null;
    }

    internal static bool IsComparisonOperator(BinaryOperator op) =>
        op is BinaryOperator.Equal or BinaryOperator.NotEqual
            or BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
            or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual;

    private SemanticType? TryInferEqualityComplement(
        BinaryOperator op, TypeSymbol typeSymbol, SemanticType right, SemanticType left)
    {
        // Own AND inherited declarations (#1719): the complement of an inherited __eq__ is as real
        // as the complement of an own one — the emitted operator != binds for a derived receiver.
        var eqMethods = CollectOperatorOverloads(typeSymbol, DunderNames.Eq);
        var neMethods = CollectOperatorOverloads(typeSymbol, DunderNames.Ne);

        if (op == BinaryOperator.Equal && neMethods.Count > 0 && eqMethods.Count == 0)
        {
            if (FindBestOverload(neMethods, right, left) != null)
                return SemanticType.Bool;
        }
        else if (op == BinaryOperator.NotEqual && eqMethods.Count > 0 && neMethods.Count == 0)
        {
            if (FindBestOverload(eqMethods, right, left) != null)
                return SemanticType.Bool;
        }

        return null;
    }

    /// <summary>The dunder that answers <c>==</c> when only <c>__ne__</c> is declared, and vice versa; null otherwise.</summary>
    internal static string? EqualityComplementDunder(string dunderName) => dunderName switch
    {
        DunderNames.Eq => DunderNames.Ne,
        DunderNames.Ne => DunderNames.Eq,
        _ => null
    };

    /// <summary>The operator form of <see cref="EqualityComplementDunder(string)"/>.</summary>
    internal static string? EqualityComplementDunder(BinaryOperator op)
        => BinaryOperatorToDunder(op) is { } dunder ? EqualityComplementDunder(dunder) : null;

    /// <summary>
    /// The dunder python3 tries on the RIGHT operand when the left has none for a comparison: the
    /// same dunder for <c>==</c>/<c>!=</c>, the mirror for the ordering pairs. Null for every other
    /// operator — arithmetic reflection (<c>__radd__</c>) is not a Sharpy feature.
    /// </summary>
    internal static string? ReflectedComparisonDunder(BinaryOperator op) => op switch
    {
        BinaryOperator.Equal => DunderNames.Eq,
        BinaryOperator.NotEqual => DunderNames.Ne,
        BinaryOperator.LessThan => DunderNames.Gt,
        BinaryOperator.GreaterThan => DunderNames.Lt,
        BinaryOperator.LessThanOrEqual => DunderNames.Ge,
        BinaryOperator.GreaterThanOrEqual => DunderNames.Le,
        _ => null
    };

    /// <summary>
    /// Whether <paramref name="op"/> on these operands resolves through the RIGHT operand's
    /// reflected dunder (#1719) — the one arbiter for inference, the lowering tag the emitter reads
    /// and the operator validator, so the three cannot disagree about which operand dispatches.
    /// </summary>
    internal bool IsReflectedUserComparison(BinaryOperator op, SemanticType left, SemanticType right)
        => SelectReflectedComparison(op, left, right) != null;

    /// <summary>
    /// The reflected overload on the RIGHT operand's type that answers <paramref name="op"/> for a
    /// left operand of type <paramref name="left"/>, or null. Non-null only when the LEFT operand's
    /// own type declares no applicable dunder (own, inherited, or equality complement) — python3
    /// tries the left first and reflects only on NotImplemented.
    /// </summary>
    private FunctionSymbol? SelectReflectedComparison(BinaryOperator op, SemanticType left, SemanticType right)
    {
        var reflected = ReflectedComparisonDunder(op);
        if (reflected == null || OperatorReceiverSymbol(right) is not { } rightSymbol)
            return null;

        if (LeftDunderApplies(op, left, right))
            return null;

        var methods = CollectOperatorOverloads(rightSymbol, reflected);
        if (methods.Count == 0 && EqualityComplementDunder(op) is { } complement)
            methods = CollectOperatorOverloads(rightSymbol, complement);

        return methods.Count == 0 ? null : FindBestOverload(methods, left, right);
    }

    private bool LeftDunderApplies(BinaryOperator op, SemanticType left, SemanticType right)
    {
        var dunder = BinaryOperatorToDunder(op);
        if (dunder == null || OperatorReceiverSymbol(left) is not { } leftSymbol)
            return false;

        var methods = CollectOperatorOverloads(leftSymbol, dunder);
        if (methods.Count > 0 && FindBestOverload(methods, right, left) != null)
            return true;

        return TryInferEqualityComplement(op, leftSymbol, right, left) != null;
    }

    /// <summary>
    /// Whether an <c>__eq__</c>/<c>__ne__</c> overload (own or inherited) takes a parameter that
    /// ADMITS a bare <c>None</c> — <c>T | None</c> or <c>object</c>. <c>T?</c> (Optional) does not:
    /// its absence is <c>None()</c>, and a bare None into it is refused everywhere (R-G).
    /// </summary>
    private static bool HasEqualityDunderAdmittingNone(TypeSymbol symbol)
        => CollectOperatorOverloads(symbol, DunderNames.Eq)
            .Concat(CollectOperatorOverloads(symbol, DunderNames.Ne))
            .Any(m => m.Parameters.Count >= 2
                && m.Parameters[^1].Type is NullableType or { IsObjectLike: true });

    /// <summary>
    /// Selects the best operator-dunder / <c>__getitem__</c> overload for a single (non-self)
    /// argument. A lone candidate has no rival to be ambiguous with, but its operand is still
    /// type-checked (<see cref="AcceptsArgument"/>) — being the only overload rules out ambiguity,
    /// not a type error. Multiple candidates route through the shared deterministic betterness core
    /// via <see cref="DeterministicBinaryOverloadResolver"/>, so resolution is order-independent and
    /// uses the same specificity tiebreak as call resolution (#975) — replacing the former
    /// first-match-wins tiers (including the unconstrained bare <c>TypeParameterType</c> wildcard,
    /// which the core now ranks by specificity like any other).
    /// </summary>
    /// <param name="receiver">
    /// The type the operator or indexer was resolved ON, when the caller knows it — the
    /// instantiation whose type arguments close the candidate's open parameter types. Null leaves
    /// those parameters open, and an open position is a wildcard to the operand check.
    /// </param>
    private FunctionSymbol? FindBestOverload(
        IReadOnlyList<FunctionSymbol> candidates, SemanticType argumentType, SemanticType? receiver = null)
    {
        if (candidates.Count == 0)
            return null;

        if (candidates.Count == 1)
            return AcceptsArgument(candidates[0], argumentType, receiver) ? candidates[0] : null;

        if (DeterministicBinaryOverloadResolver != null)
            return DeterministicBinaryOverloadResolver(candidates, argumentType, receiver);

        // Standalone service with no TypeChecker host: deterministic exact-match fallback. In the
        // full pipeline the resolver is always injected; this path exists only so unit tests that
        // construct the service directly do not NRE if they ever reach it.
        return candidates.FirstOrDefault(c =>
            c.Parameters.Count >= 2 && c.Parameters[^1].Type.Equals(argumentType));
    }

    /// <summary>
    /// Whether a lone operator candidate can accept <paramref name="argumentType"/> in its operand
    /// position.
    /// </summary>
    /// <remarks>
    /// A single candidate used to be returned unconditionally, on the reasoning that one overload
    /// admits no ambiguity and the operator validator would report any type error. It does not:
    /// <c>Sharpy.List&lt;T&gt;</c> declares exactly one <c>operator +</c>, so <c>list[int] + 5</c>
    /// resolved, typed as <c>list[int]</c>, and emitted C# that Roslyn rejected with CS0019 —
    /// surfacing as SPY0908, an internal error, for ordinary user code. The same type's
    /// <c>operator *</c> has two overloads and was refused correctly all along: the SIZE of the
    /// candidate list, not the operand, decided whether a type check happened (#1253, #1311).
    /// <para>
    /// The operand is <c>Parameters[^1]</c> — located by SHAPE, never by name. An operator
    /// discovered from CLR metadata carries its declared parameter names (<c>left</c>/<c>right</c>)
    /// verbatim, so any rule keyed on a leading <c>self</c> skips exactly the operators the
    /// language's own collection types declare.
    /// </para>
    /// <para>
    /// Refusal takes proof, never mere doubt — a candidate wrongly refused here reports a type
    /// error on code that compiles. The proof is <see cref="OperandAssignability"/>, the host's one
    /// argument-binding relation, which already models numeric widening, generic variance, CLR
    /// provenance, string-backed enums and delegate shapes; this seam adds no second opinion, only
    /// the receiver substitution that closes the operand and the wildcard treatment of whatever
    /// stays open.
    /// </para>
    /// </remarks>
    private bool AcceptsArgument(FunctionSymbol candidate, SemanticType argumentType, SemanticType? receiver)
    {
        if (candidate.Parameters.Count < 2)
            return true;

        return OperandAccepts(CloseOverReceiver(candidate.Parameters[^1].Type, receiver), argumentType);
    }

    /// <summary>
    /// The declared operand type with the receiver's type arguments substituted in, so
    /// <c>List&lt;T&gt; operator +(List&lt;T&gt;, List&lt;T&gt;)</c> on a <c>list[int]</c> receiver is
    /// checked as the <c>list[int]</c>-taking operator it actually is. Left open, the parameter
    /// matches every element type, which is how <c>list[int] + list[str]</c> reached codegen.
    /// </summary>
    internal static SemanticType CloseOverReceiver(SemanticType parameterType, SemanticType? receiver)
    {
        if (receiver is not GenericType { GenericDefinition: { } definition } instantiation)
            return parameterType;

        var typeParameters = definition.TypeParameters;
        if (typeParameters.Count == 0 || typeParameters.Count != instantiation.TypeArguments.Count)
            return parameterType;

        var substitutions = new Dictionary<string, SemanticType>(typeParameters.Count, StringComparer.Ordinal);
        for (int i = 0; i < typeParameters.Count; i++)
            substitutions[typeParameters[i].Name] = instantiation.TypeArguments[i];

        return TypeSubstitution.Apply(parameterType, substitutions);
    }

    /// <summary>
    /// Whether an argument of <paramref name="argumentType"/> can reach an operand position declared
    /// as <paramref name="parameterType"/>. The verdict is <see cref="OperandAssignability"/>'s — the
    /// host's one argument-binding relation — for every operand it can rule on; this method only
    /// decides which operands it can be asked about at all, and answers "yes" for the rest.
    /// </summary>
    private bool OperandAccepts(SemanticType parameterType, SemanticType argumentType)
    {
        // No host, no authority, no refusal. The check can only narrow what resolution already
        // accepted, so an un-injected service must lose the diagnostic, never invent one.
        if (OperandAssignability is not { } isAssignable)
            return true;

        // An operand still open after receiver substitution stands for whatever the receiver would
        // have bound it to, and an error placeholder stands for anything. Assignability answers a
        // different question about both — `list[int]` is not assignable to `list[T]` — so they are
        // settled here rather than passed on. `ResolveOverloadCore` guards its own
        // IsArgumentAssignable call the same way (Calls.Overloads.cs, the ContainsTypeParameter
        // skip); this is that rule at the operator seam.
        if (parameterType is SelfType || ContainsOpenPosition(parameterType))
            return true;
        if (argumentType is TypeParameterType or UnknownType)
            return true;

        return isAssignable(argumentType, parameterType);
    }

    /// <summary>
    /// Whether any position of <paramref name="type"/> is still unbound — an un-substituted
    /// <see cref="TypeParameterType"/>, or the <see cref="UnknownType"/> an empty literal and an
    /// earlier error both leave behind. Structural, not semantic: it decides whether the operand is
    /// a question assignability can be asked about, and deliberately decides nothing about the types
    /// themselves.
    /// </summary>
    private static bool ContainsOpenPosition(SemanticType type) => type switch
    {
        TypeParameterType => true,
        UnknownType => true,
        GenericType generic => generic.TypeArguments.Any(ContainsOpenPosition),
        NullableType nullable => ContainsOpenPosition(nullable.UnderlyingType),
        OptionalType optional => ContainsOpenPosition(optional.UnderlyingType),
        TupleType tuple => tuple.ElementTypes.Any(ContainsOpenPosition),
        FunctionType function => function.ParameterTypes.Any(ContainsOpenPosition)
            || ContainsOpenPosition(function.ReturnType),
        _ => false
    };

    private SemanticType? TryInferClrBinaryOp(BinaryOperator op, SemanticType left, SemanticType right)
    {
        var clrMethodName = BinaryOperatorToClrMethod(op);
        if (clrMethodName == null)
            return null;

        var leftClrType = GetClrType(left);
        var rightClrType = GetClrType(right);
        if (leftClrType == null || rightClrType == null)
            return null;

        // Collect operator candidates from BOTH operand types — C# overload resolution unions
        // the user-defined operators declared on each operand's type before picking the best
        // match. This lets `int + Fraction` see Fraction.op_Addition(long, Fraction) (#887).
        var candidates = new List<System.Reflection.MethodInfo>();
        CollectClrOperators(leftClrType, clrMethodName, candidates);
        if (rightClrType != leftClrType)
            CollectClrOperators(rightClrType, clrMethodName, candidates);

        // Resolve using C# conversion rules: prefer exact parameter matches, then builtin
        // numeric widening (int → long, …), then user-defined op_Implicit (int → Fraction, …).
        var resolved = ResolveClrBinaryOperator(candidates, leftClrType, rightClrType);
        if (resolved != null)
            return _clrTypeMapper.Value.MapReturnType(resolved);

        // Equality fallback: CLR types that implement IEquatable<self>, override Equals(object),
        // or are value types/enums but define no op_Equality still support ==/!=. The result is
        // bool; codegen lowers it to an Equals call (BinaryOpLowering.EqualsCallInstance/Static) because a native
        // C# == would be reference equality (wrong) or fail to compile for elementless types.
        if (IsClrEqualsFallback(op, left, right))
            return SemanticType.Bool;

        return null;
    }

    /// <summary>
    /// Adds the operator overloads named <paramref name="clrMethodName"/> declared on
    /// <paramref name="clrType"/> to <paramref name="into"/>, skipping duplicates.
    /// </summary>
    private void CollectClrOperators(Type clrType, string clrMethodName, List<System.Reflection.MethodInfo> into)
    {
        var operators = _clrMemberCache.GetOperatorMethods(clrType);
        if (operators.TryGetValue(clrMethodName, out var methods))
        {
            foreach (var method in methods)
            {
                if (!into.Contains(method))
                    into.Add(method);
            }
        }
    }

    /// <summary>
    /// Resolves a binary operator overload following C# rules: each candidate's two parameters
    /// must accept the operand types by exact match, builtin numeric widening, or a user-defined
    /// implicit conversion (in that order of preference, lower score = better). Returns the single
    /// best candidate, or null when nothing matches or the best score is shared by candidates with
    /// differing return types (ambiguous → SPY0222).
    /// </summary>
    private System.Reflection.MethodInfo? ResolveClrBinaryOperator(
        List<System.Reflection.MethodInfo> candidates, Type leftClrType, Type rightClrType)
    {
        System.Reflection.MethodInfo? best = null;
        int bestScore = int.MaxValue;
        bool ambiguous = false;

        foreach (var method in candidates)
        {
            var parameters = method.GetParameters();
            if (parameters.Length != 2)
                continue;

            var leftRank = ClrConversionRank(leftClrType, parameters[0].ParameterType);
            var rightRank = ClrConversionRank(rightClrType, parameters[1].ParameterType);
            if (leftRank < 0 || rightRank < 0)
                continue;

            var score = leftRank + rightRank;
            if (score < bestScore)
            {
                bestScore = score;
                best = method;
                ambiguous = false;
            }
            else if (score == bestScore && best != null && best.ReturnType != method.ReturnType)
            {
                ambiguous = true;
            }
        }

        return ambiguous ? null : best;
    }

    /// <summary>Rank assigned to a user-defined <c>op_Implicit</c> conversion — strictly worse than
    /// any builtin widening (whose rank is 1 + a conversion cost ≤ <c>1 + int→decimal = 6</c>), per the
    /// spec's conversion-cost ranking.</summary>
    private const int UserDefinedConversionRank = 1000;

    /// <summary>
    /// Conversion rank from an argument CLR type to a parameter CLR type, following the spec's
    /// conversion-cost ranking (docs/language_specification/overload_resolution.md): 0 = exact,
    /// 1 = reference/inheritance assignability, then numeric widening ranked by
    /// <see cref="PrimitiveCatalog.ImplicitConversionCost"/> (<c>1 + cost</c>, so ≥ 3 — strictly worse
    /// than a reference conversion, and a closer target ranks lower), then user-defined
    /// <c>op_Implicit</c> (<see cref="UserDefinedConversionRank"/>, strictly worse than any builtin
    /// widening). Returns -1 when no implicit conversion exists. Lower is preferred. This is the single
    /// PrimitiveCatalog ranking; no separate numeric scheme lives here.
    /// </summary>
    private int ClrConversionRank(Type argClrType, Type paramClrType)
    {
        if (argClrType == paramClrType)
            return 0;

        // Reference / inheritance conversions (derived → base, type → interface).
        if (paramClrType.IsAssignableFrom(argClrType))
            return 1;

        // Builtin numeric widening (int → long, int → double, float → double, …) — ranked by the
        // single PrimitiveCatalog conversion cost so a closer target beats a farther one and every
        // widening ranks strictly worse than a reference conversion.
        var fromInfo = PrimitiveCatalog.GetByClrType(argClrType);
        var toInfo = PrimitiveCatalog.GetByClrType(paramClrType);
        if (fromInfo != null && toInfo != null)
        {
            var cost = PrimitiveCatalog.ImplicitConversionCost(fromInfo, toInfo);
            if (cost != PrimitiveCatalog.NoImplicitConversion)
                return 1 + cost; // cost ≥ 2 for a widening → rank ≥ 3 (> reference's 1)
        }

        // User-defined implicit conversions: op_Implicit may be declared on either the target
        // (parameter) type or the source (argument) type. Strictly worse than any builtin widening.
        if (HasImplicitConversion(paramClrType, argClrType, paramClrType)
            || HasImplicitConversion(argClrType, argClrType, paramClrType))
            return UserDefinedConversionRank;

        return -1;
    }

    /// <summary>
    /// Returns true when <paramref name="definingType"/> declares an <c>op_Implicit</c> that
    /// converts from <paramref name="fromType"/> to <paramref name="toType"/>.
    /// </summary>
    private bool HasImplicitConversion(Type definingType, Type fromType, Type toType)
    {
        var operators = _clrMemberCache.GetOperatorMethods(definingType);
        if (!operators.TryGetValue("op_Implicit", out var methods))
            return false;

        foreach (var method in methods)
        {
            var ps = method.GetParameters();
            if (ps.Length == 1 && method.ReturnType == toType
                && ps[0].ParameterType.IsAssignableFrom(fromType))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Returns true when an equality operation (<c>==</c>/<c>!=</c>) compares the None literal
    /// (<see cref="VoidType"/>) against a reference-semantics type (a non-value-type
    /// <see cref="UserDefinedType"/>, <c>str</c>, or a collection <see cref="GenericType"/>).
    /// Such comparisons are a null check and yield <see cref="SemanticType.Bool"/>, lowered by
    /// codegen to a C# null pattern (<see cref="BinaryOpLowering.NoneCheck"/>). Exactly one operand
    /// must be the None literal. NullableType/OptionalType and non-nullable value types are excluded:
    /// the former have dedicated handling, the latter must keep emitting SPY0222 (#901).
    /// <para>
    /// Invariant (#911): a <see cref="VoidType"/> operand reaching equality inference/lowering is
    /// guaranteed to be the <c>None</c> literal — void-returning call operands are rejected earlier
    /// in <c>TypeChecker.CheckBinaryOp</c> with SPY0329 before this classifier or
    /// <see cref="GetBinaryOpLowering"/> runs. (A third consumer, <c>OperatorValidator</c>, reads
    /// the lowering type-wise only to suppress SPY0402; it never selects operands, so it is benign.)
    /// </para>
    /// </summary>
    private static bool IsNoneReferenceEquality(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (op is not (BinaryOperator.Equal or BinaryOperator.NotEqual))
            return false;

        var leftIsNone = left is VoidType;
        var rightIsNone = right is VoidType;

        // Exactly one operand must be the None literal.
        if (leftIsNone == rightIsNone)
            return false;

        var other = leftIsNone ? right : left;

        // A user __eq__/__ne__ (own or inherited) whose parameter ADMITS a bare None — `T | None`,
        // `object` — is python3's dispatch, and the #1079 null check yields to it (#1719, plan-499995
        // Design Decision 6). `T?` (Optional) does not admit a bare None and neither does a
        // class-typed parameter, so those keep the null check.
        if (OperatorReceiverSymbol(TypeChecker.OperandView(other)) is { } receiver
            && HasEqualityDunderAdmittingNone(receiver))
            return false;

        return IsNoneCheckReferenceType(other);
    }

    /// <summary>
    /// True when <c>==</c>/<c>!=</c> compares the <c>None</c> literal against a CLR reference type — a
    /// type with a CLR identity of its own rather than one declared in Sharpy source or collapsed onto a
    /// Sharpy builtin — whether the operand is the bare <c>T</c> (declared, or narrowed by assignment or
    /// by <c>is not None</c>) or <c>T | None</c> (<see cref="NullableType"/>). One rule for every such
    /// operand (#2238, ruling R-ES, lifting #2221's R-DX part 1 for CLR types): the comparison is
    /// admitted and lowers to the native <c>x == (T?)null</c>, which runs T's <c>operator ==</c> — Unity's
    /// destroyed-object "fake null" answers True — while <c>is None</c> stays the reference null check
    /// that never runs user code (#2224, ruling R-EJ).
    /// <para>Out of scope by construction: <c>str</c> and the Sharpy collections (Sharpy surface whose
    /// <c>== None</c> the spec documents), Sharpy-source classes (no CLR identity at check time; their
    /// <c>== None</c> dispatches through <c>__eq__</c>, #1719), value types (SPY0222), and the Optional
    /// family, which is not <see cref="UserDefinedType"/>/<see cref="GenericType"/>.</para>
    /// </summary>
    internal bool IsClrReferenceNoneEquality(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (op is not (BinaryOperator.Equal or BinaryOperator.NotEqual))
            return false;

        var leftIsNone = left is VoidType;
        var rightIsNone = right is VoidType;
        if (leftIsNone == rightIsNone)
            return false;

        var other = leftIsNone ? right : left;
        if (other is NullableType nullable)
            other = nullable.UnderlyingType;
        return HasClrReferenceIdentity(TypeChecker.OperandView(other));
    }

    /// <summary>
    /// The typed-null slot of a CLR-reference <c>== None</c> / <c>!= None</c>
    /// (<see cref="IsClrReferenceNoneEquality"/>): <c>T | None</c> for the reference type <c>T</c>, or null
    /// for every other comparison. The None operand is emitted cast to it, <c>x == (T?)null</c>, so C#
    /// binds T's SAME-TYPE <c>operator ==</c> (or reference equality when T declares none) — a bare
    /// <c>null</c> converts to every nullable formal and is ambiguous (CS9342) on a type with a second
    /// <c>op_Equality</c> overload (#2238, cure A). Always recorded for this lowering: one emit shape.
    /// </summary>
    internal SemanticType? ClrReferenceNoneComparandSlot(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (!IsClrReferenceNoneEquality(op, left, right))
            return null;

        var other = left is VoidType ? right : left;
        return other as NullableType ?? new NullableType { UnderlyingType = TypeChecker.OperandView(other) };
    }

    /// <summary>
    /// Whether <paramref name="type"/> is a CLR reference type spelled by its CLR identity: a
    /// discovered <see cref="UserDefinedType"/> (its symbol carries a reference <see cref="Type"/>), or
    /// a constructed CLR generic whose definition the bridge does NOT collapse onto a Sharpy builtin
    /// (<c>HashSet[int]</c> keeps its identity, <c>list[int]</c> does not —
    /// <see cref="ClrTypeBridge.MapsToSharpyBuiltin"/>, the one place that decides it).
    /// </summary>
    private bool HasClrReferenceIdentity(SemanticType type) => type switch
    {
        UserDefinedType { ClrType: { IsValueType: false } } => true,
        GenericType { GenericDefinition.ClrType: { IsValueType: false } definition }
            => !_clrTypeMapper.Value.MapsToSharpyBuiltin(definition),
        _ => false,
    };

    /// <summary>
    /// Reference-semantics classification for the non-None operand of an <c>== None</c>/<c>!= None</c>
    /// comparison: <c>str</c>, collection generics, and class/interface/delegate user-defined types
    /// are reference types; numerics, bools, structs, enums, and unions are value types.
    /// </summary>
    private static bool IsNoneCheckReferenceType(SemanticType type)
    {
        type = TypeChecker.OperandView(type);
        return type switch
        {
            // Among builtin primitives only str (System.String) is a reference type.
            BuiltinType => type == SemanticType.Str,
            // Collection generics (list/dict/set/...) are reference types.
            GenericType => true,
            UserDefinedType udt => IsReferenceUserType(udt),
            _ => false,
        };
    }

    private static bool IsReferenceUserType(UserDefinedType udt)
    {
        // Prefer CLR type info when available (CLR-discovered types): structs/enums are value types.
        if (udt.ClrType is Type clr)
            return !clr.IsValueType;

        // Sharpy-defined types not yet mapped to a CLR type: classify by declared kind.
        // A null Symbol (error recovery / undiscovered CLR type) conservatively returns
        // false: the comparison is excluded from the NoneCheck lowering and falls through
        // to the pre-existing diagnostics path, never to a silent null check.
        return udt.Symbol?.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Delegate;
    }

    /// <summary>
    /// Returns true when an equality operation (<c>==</c>/<c>!=</c>) on two CLR-backed types
    /// must be resolved via <c>Equals</c> rather than a native operator: the operands denote
    /// the same (or mutually assignable) CLR type, that type defines no <c>op_Equality</c>, and
    /// it nonetheless has meaningful value/structural equality (implements <c>IEquatable&lt;self&gt;</c>,
    /// overrides <c>Equals(object)</c>, or is a value type / enum). Used for both type inference
    /// and the <c>EqualsCall*</c> codegen decision.
    /// </summary>
    private bool IsClrEqualsFallback(BinaryOperator op, SemanticType left, SemanticType right)
    {
        if (op is not (BinaryOperator.Equal or BinaryOperator.NotEqual))
            return false;

        // Only CLR-discovered user-defined types use this fallback. Builtin primitives
        // (int, bool, str, …) already resolve via TryInferBuiltinBinaryOp with a native
        // operator and must not be rerouted to Equals just because they are value types.
        if (left is not UserDefinedType || right is not UserDefinedType)
            return false;

        var leftClrType = GetClrType(left);
        var rightClrType = GetClrType(right);
        if (leftClrType == null || rightClrType == null)
            return false;

        // Operands must denote the same CLR type, or be mutually assignable user-defined types.
        if (!left.IsAssignableTo(right) && !right.IsAssignableTo(left))
            return false;

        // Enums support a native C# == (backed by their integer value); they are handled by
        // the enum path during inference and must not be rerouted through a boxing Equals call.
        if (leftClrType.IsEnum || rightClrType.IsEnum)
            return false;

        // If either side defines an op_Equality, the native-operator path owns this case.
        if (DefinesEqualityOperator(leftClrType) || DefinesEqualityOperator(rightClrType))
            return false;

        // Supported when the type gives structural/value equality via Equals: it implements
        // IEquatable<self>, overrides Equals(object), or is a (non-enum) value type — for which
        // a native C# == would not even compile without an op_Equality.
        return ImplementsSelfEquatable(leftClrType) || OverridesObjectEquals(leftClrType)
            || leftClrType.IsValueType;
    }

    private bool DefinesEqualityOperator(Type clrType)
        => _clrMemberCache.GetOperatorMethods(clrType).ContainsKey("op_Equality");

    private static bool ImplementsSelfEquatable(Type clrType)
    {
        var equatable = typeof(IEquatable<>).MakeGenericType(clrType);
        return equatable.IsAssignableFrom(clrType);
    }

    private static bool OverridesObjectEquals(Type clrType)
    {
        var equals = clrType.GetMethod(nameof(object.Equals), new[] { typeof(object) });
        return equals != null && equals.DeclaringType != typeof(object);
    }

    #endregion

    #region Unary Operations

    /// <summary>
    /// Infers the result type of a unary operation.
    /// Returns null if the operation is not supported for the given type.
    /// </summary>
    public SemanticType? InferUnaryOpType(UnaryOperator op, SemanticType operand)
    {
        // Check cache first
        var cacheKey = (op, operand);
        if (_unaryOpCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var result = InferUnaryOpTypeUncached(op, operand);
        _unaryOpCache[cacheKey] = result;
        return result;
    }

    private SemanticType? InferUnaryOpTypeUncached(UnaryOperator op, SemanticType operand)
    {
        // 'not' always returns bool
        if (op == UnaryOperator.Not)
            return SemanticType.Bool;

        // Try builtin types
        var builtinResult = TryInferBuiltinUnaryOp(op, operand);
        if (builtinResult != null)
            return builtinResult;

        // Try user-defined types
        var userResult = TryInferUserDefinedUnaryOp(op, operand);
        if (userResult != null)
            return userResult;

        // Try CLR operators
        var clrResult = TryInferClrUnaryOp(op, operand);
        if (clrResult != null)
            return clrResult;

        return null;
    }

    private SemanticType? TryInferBuiltinUnaryOp(UnaryOperator op, SemanticType operand)
    {
        // Bitwise not on integers
        if (TypeUtils.IsInteger(operand) && op == UnaryOperator.BitwiseNot)
            return ApplyIntegerFloor(operand);

        // Numeric unary operators
        if (TypeUtils.IsNumeric(operand))
        {
            return op switch
            {
                // Unary `-` on an unsigned operand is NOT the identity on width (§12.9.3): the
                // predefined operators are `-(int)`, `-(long)`, `-(float)`, `-(double)`,
                // `-(decimal)`, so a `uint` operand widens to `long` — verified: `(-someUint)`
                // has CLR type System.Int64 — and a `ulong` operand matches NO operator at all,
                // which C# reports as CS0023. Typing `-u32` as uint32 made every store of it
                // SPY0908/CS0266, and `-u64` reached the emitter and ICEd with CS0023 (#1666).
                UnaryOperator.Minus when operand == SemanticType.UInt => SemanticType.Long,
                UnaryOperator.Minus when operand == SemanticType.ULong => null,

                // Unary `+` keeps its operand's width for both unsigned types (`+(uint)` and
                // `+(ulong)` are predefined), so it does not share the arms above.
                UnaryOperator.Plus or UnaryOperator.Minus =>
                    TypeUtils.IsInteger(operand) ? ApplyIntegerFloor(operand) : operand,
                _ => null
            };
        }

        return null;
    }

    private SemanticType? TryInferUserDefinedUnaryOp(UnaryOperator op, SemanticType operand)
    {
        var dunderName = UnaryOperatorToDunder(op);
        if (dunderName == null)
            return null;

        TypeSymbol? typeSymbol = operand switch
        {
            UserDefinedType udt => udt.Symbol,
            GenericType gt => gt.GenericDefinition,
            _ => null
        };

        if (typeSymbol != null &&
            typeSymbol.OperatorMethods.TryGetValue(dunderName, out var methods))
        {
            var method = methods.FirstOrDefault();
            if (method != null)
            {
                if (method.ReturnType is GenericType retGeneric
                    && operand is GenericType operandGeneric
                    && retGeneric.Name == operandGeneric.Name
                    && retGeneric.TypeArguments.Any(a => a is TypeParameterType))
                    return operand;
                return method.ReturnType;
            }
        }

        return null;
    }

    private SemanticType? TryInferClrUnaryOp(UnaryOperator op, SemanticType operand)
    {
        var clrMethodName = UnaryOperatorToClrMethod(op);
        if (clrMethodName == null)
            return null;

        var clrType = GetClrType(operand);
        if (clrType == null)
            return null;

        var operators = _clrMemberCache.GetOperatorMethods(clrType);
        if (operators.TryGetValue(clrMethodName, out var operatorMethods))
        {
            foreach (var method in operatorMethods)
            {
                var parameters = method.GetParameters();
                if (parameters.Length == 1 && parameters[0].ParameterType == clrType)
                {
                    return _clrTypeMapper.Value.MapReturnType(method);
                }
            }
        }

        return null;
    }

    #endregion

    #region Augmented Assignment Inference

    /// <summary>
    /// Infers the result type of an augmented assignment operation (+=, -=, *=, etc.).
    /// Returns null if the operation is not supported for the given types.
    /// </summary>
    /// <remarks>
    /// Augmented assignment desugars to the regular binary operator (e.g., += uses __add__).
    /// In-place operators do not exist in Sharpy.
    /// </remarks>
    public SemanticType? InferAugmentedAssignmentType(
        AssignmentOperator op,
        SemanticType targetType,
        SemanticType valueType)
    {
        // Simple assignment doesn't need type inference
        if (op == AssignmentOperator.Assign)
        {
            return valueType;
        }

        // Special case for ??=: result type is the target type (nullable)
        if (op == AssignmentOperator.NullCoalesceAssign)
        {
            return InferNullCoalesceType(targetType, valueType) != null ? targetType : null;
        }

        // Use regular binary operator (e.g., __add__ for +=)
        // In-place operators don't exist in Sharpy; augmented assignment desugars to x = x op y
        var binaryOp = AssignmentOperatorToBinaryOperator(op);
        if (binaryOp != null)
        {
            return InferBinaryOpType(binaryOp.Value, targetType, valueType);
        }

        return null;
    }

    private static BinaryOperator? AssignmentOperatorToBinaryOperator(AssignmentOperator op)
    {
        return op switch
        {
            AssignmentOperator.PlusAssign => BinaryOperator.Add,
            AssignmentOperator.MinusAssign => BinaryOperator.Subtract,
            AssignmentOperator.StarAssign => BinaryOperator.Multiply,
            AssignmentOperator.MatMulAssign => BinaryOperator.MatMul,
            AssignmentOperator.SlashAssign => BinaryOperator.Divide,
            AssignmentOperator.DoubleSlashAssign => BinaryOperator.FloorDivide,
            AssignmentOperator.PercentAssign => BinaryOperator.Modulo,
            AssignmentOperator.PowerAssign => BinaryOperator.Power,
            AssignmentOperator.AndAssign => BinaryOperator.BitwiseAnd,
            AssignmentOperator.OrAssign => BinaryOperator.BitwiseOr,
            AssignmentOperator.XorAssign => BinaryOperator.BitwiseXor,
            AssignmentOperator.LeftShiftAssign => BinaryOperator.LeftShift,
            AssignmentOperator.RightShiftAssign => BinaryOperator.RightShift,
            AssignmentOperator.NullCoalesceAssign => BinaryOperator.NullCoalesce,
            _ => null
        };
    }

    #endregion

    #region Protocol Type Inference

    /// <summary>
    /// Infers the element type when iterating over a container.
    /// Returns null if the type is not iterable.
    /// </summary>
    public SemanticType? InferIterableElementType(SemanticType iterableType)
    {
        // T | None (C# nullable interop) is iterable as its underlying type (null fails at
        // runtime — Python-parity). OptionalType (T?) is strict and is NOT unwrapped here.
        iterableType = UnwrapNullable(iterableType);

        // Dict view types: items() yields (K, V) tuples, keys() yields K, values() yields V
        if (iterableType is GenericType { Name: BuiltinNames.DictItemsView } itemsView && itemsView.TypeArguments.Count == 2)
            return new TupleType { ElementTypes = new List<SemanticType>(itemsView.TypeArguments) };
        if (iterableType is GenericType { Name: BuiltinNames.DictKeyView } keyView && keyView.TypeArguments.Count == 2)
            return keyView.TypeArguments[0];
        if (iterableType is GenericType { Name: BuiltinNames.DictValuesView } valuesView && valuesView.TypeArguments.Count == 2)
            return valuesView.TypeArguments[1];

        // A user generic host's own __iter__/__getitem__ (#1859), substituted through the receiver's
        // own type arguments — BEFORE the builtin-container TypeArguments[0] guess below, which
        // otherwise answers the receiver's OWN first type argument for a non-generator __iter__ whose
        // declared element is unrelated (b04: declared str, guessed int32 — the inert-fix trap this
        // ordering exists to avoid). Scoped to GenericType: a plain UserDefinedType host already
        // resolves correctly further down and needs no substitution (identity). The lookup walks the
        // BASE CHAIN (ProtocolMembership.FindDunderInChain) so an INHERITED __iter__/__getitem__
        // resolves like a declared one — the same chain-awareness InferReversedElementType and
        // TryResolveCallableObject already have for __reversed__/__call__ (#1859, DerivedOfGeneric).
        if (iterableType is GenericType && TypeChecker.TryGetGenericHostCore(iterableType, _symbolTable) is { } host)
        {
            var iterMethod = ProtocolMembership.FindDunderInChain(host.Definition, DunderNames.Iter);
            if (iterMethod != null
                && (iterMethod.IsGenerator || IterableElementDecider.IsRecognizedProducerType(iterMethod.ReturnType)))
            {
                // The decider (#1832): a generator's return IS the element; a non-generator's names
                // the PRODUCER and is unpeeled to it — not narrowed to Sharpy's own Iterator[T]
                // spelling only (IEnumerator[T]/IEnumerable[T] are legal non-generator returns too).
                // Gated on IsRecognizedProducerType so a __next__-based enumerator's self-referential
                // __iter__ (-> Counter: return self) is left to the __getitem__/CLR arms below rather
                // than wrongly answered as its own receiver type.
                var unpeeled = IterableElementDecider.UnpeelProducerType(iterMethod.ReturnType, iterMethod.IsGenerator);
                if (unpeeled != SemanticType.Unknown && unpeeled != SemanticType.Void)
                    return host.Substitute(unpeeled);
            }

            var hostGetitemMethod = ProtocolMembership.FindDunderInChain(host.Definition, DunderNames.GetItem);
            if (hostGetitemMethod?.ReturnType is { } hostItemType && hostItemType != SemanticType.Unknown)
            {
                return host.Substitute(hostItemType);
            }

            // A user generic host with NEITHER __iter__ nor __getitem__ is not forward-iterable this
            // way — the TypeArguments[0] convention below is for BUILTIN containers (list/dict/set)
            // only and must never guess a USER declaration's element as its own first type argument.
            // Without this, a host declaring ONLY __reversed__ (no __iter__/__getitem__) fell through
            // to that guess here, and InferReversedElementType (which tries this method FIRST) never
            // got a chance to answer from __reversed__ itself.
            return null;
        }

        // Generic containers
        if (iterableType is GenericType generic && generic.TypeArguments.Count > 0)
        {
            // For dict, iteration yields keys (first type argument)
            return generic.TypeArguments[0];
        }

        // Tuples — the slot-less data-level arm-2 answer: one element type that accepts all
        // others via IsAssignableTo, or null if the tuple is heterogeneous with no common type.
        // The checker's ClassifyIterableSource is the RECORDING authority (arm 1 slot-directed,
        // arm 3 refusal); this arm serves only the non-checker callers (BuiltinReturnTypeInference,
        // InferReversedElementType, etc.) that have no source node and no slot (#1783).
        if (iterableType is TupleType tuple && tuple.ElementTypes.Count > 0)
        {
            foreach (var candidate in tuple.ElementTypes)
            {
                bool acceptsAll = true;
                foreach (var et in tuple.ElementTypes)
                {
                    if (!et.IsAssignableTo(candidate))
                    {
                        acceptsAll = false;
                        break;
                    }
                }
                if (acceptsAll)
                    return candidate;
            }

            return null;
        }

        // Strings
        if (TypeChecker.OperandView(iterableType) == SemanticType.Str)
        {
            return SemanticType.Str;
        }

        // Enum types: iteration yields the enum values
        if (iterableType is UserDefinedType { Symbol.TypeKind: TypeKind.Enum })
        {
            return iterableType;
        }

        // User-defined types with __iter__() or __getitem__()
        if (iterableType is UserDefinedType udt)
        {
            // If Symbol is null (e.g., return type from CLR module discovery),
            // resolve it from the SymbolTable by name
            var symbol = udt.Symbol ?? _symbolTable.Lookup(udt.Name) as TypeSymbol;
            if (symbol != null)
            {
                var iterMethod = symbol.Methods.FirstOrDefault(m => m.Name == DunderNames.Iter);
                if (iterMethod != null
                    && (iterMethod.IsGenerator || IterableElementDecider.IsRecognizedProducerType(iterMethod.ReturnType)))
                {
                    // The decider (#1832): unpeel a non-generator's PRODUCER return to its element;
                    // a generator's return is the element already. Gated on IsRecognizedProducerType
                    // so a __next__-based enumerator's self-referential __iter__ (-> Counter: return
                    // self) falls through to __getitem__/the CLR fallback below, not answered as its
                    // own receiver type (SynthesizedInterfaceVisibilityTests' IterAndNext case).
                    var unpeeled = IterableElementDecider.UnpeelProducerType(iterMethod.ReturnType, iterMethod.IsGenerator);
                    if (unpeeled != SemanticType.Unknown && unpeeled != SemanticType.Void)
                        return unpeeled;
                }

                var getitemMethod = symbol.Methods.FirstOrDefault(m => m.Name == DunderNames.GetItem);
                if (getitemMethod?.ReturnType is { } itemType && itemType != SemanticType.Unknown)
                {
                    return itemType;
                }

                // Fallback: CLR-backed UserDefinedType implementing IEnumerable<T>
                if (symbol.ClrType != null)
                {
                    var clrElementType = GetIEnumerableElementType(symbol.ClrType);
                    if (clrElementType != null)
                    {
                        return _clrTypeMapper.Value.MapClrTypeToSemanticType(clrElementType);
                    }
                }
            }
        }

        // CLR Iterator<T> types
        if (iterableType is BuiltinType builtin && builtin.ClrType != null)
        {
            var elementType = GetIteratorElementType(builtin.ClrType);
            if (elementType != null)
                return _clrTypeMapper.Value.MapClrTypeToSemanticType(elementType);
        }

        return null;
    }

    /// <summary>
    /// The type a BARE dict has once the <see cref="IterableProjectionKind.DictKeys"/> projection is
    /// applied — <c>list[K]</c>, the iterable-of-keys Python iteration yields (#1159). This is the one
    /// rule that makes a dict acceptable where an iterable is expected: it delegates the element-type
    /// question to <see cref="InferIterableElementType"/>, the same authority that already lets
    /// <c>sorted(d)</c> through, so acceptance and iteration agree by construction. Returns null for
    /// anything that is not a bare dict — a dict VIEW (<c>d.keys()</c>/<c>.values()</c>/<c>.items()</c>)
    /// already carries its own element type and needs no re-interpretation.
    /// </summary>
    /// <remarks>
    /// Callers must additionally establish that the argument really sits in an iterable-of-keys
    /// position (the recorded projection marker) — this method answers only "what type would the
    /// projection produce", never "may the projection be applied here".
    /// </remarks>
    public SemanticType? GetProjectedDictKeysType(SemanticType type)
    {
        if (UnwrapNullable(type) is not GenericType { Name: BuiltinNames.Dict } dict
            || dict.TypeArguments.Count != 2)
        {
            return null;
        }

        if (InferIterableElementType(dict) is not { } keyType)
            return null;

        return new GenericType
        {
            Name = BuiltinNames.List,
            TypeArguments = new List<SemanticType> { keyType }
        };
    }

    /// <summary>
    /// Infers the element type produced by reversed() on a given type.
    /// Handles standard iterables (list, str, etc.) and user-defined types
    /// with __reversed__() protocol methods.
    /// </summary>
    /// <remarks>
    /// Kept separate from <see cref="InferIterableElementType"/> because reversed
    /// semantics differ from forward iteration — a type may support __reversed__
    /// without supporting __iter__ (or vice versa).
    /// </remarks>
    public SemanticType? InferReversedElementType(SemanticType type)
    {
        // First try standard iterable inference (works for list, str, etc.)
        var iterableElement = InferIterableElementType(type);
        if (iterableElement != null)
            return iterableElement;

        // Check for __reversed__ protocol method on user-defined types. The lookup walks the BASE
        // CHAIN through the protocol authority, so an INHERITED __reversed__ resolves like a
        // declared one (#1808): `class Sack(Bag)` where Bag declares it answered "no" here while
        // len/bool/in/iteration/getitem on the same receiver all answered "yes" — one receiver,
        // one protocol question, six different answers.
        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            var reversedMethod = ProtocolMembership.FindDunderInChain(
                udt.Symbol, DunderNames.Reversed);
            if (reversedMethod != null
                && (reversedMethod.IsGenerator || IterableElementDecider.IsRecognizedProducerType(reversedMethod.ReturnType)))
            {
                // The decider (#1832): a generator's return IS the element; a non-generator's names
                // the PRODUCER (Iterator[T]/IEnumerator[T]/IEnumerable[T]) and is unpeeled to it —
                // never left as the wrapper itself (c02: was Iterator[int32], not int).
                var unpeeled = IterableElementDecider.UnpeelProducerType(
                    reversedMethod.ReturnType, reversedMethod.IsGenerator);
                if (unpeeled != SemanticType.Unknown && unpeeled != SemanticType.Void)
                    return unpeeled;
            }
        }

        // A user generic host's own __reversed__ (#1859), substituted through the receiver's own
        // type arguments. A GenericType receiver never reaches the UserDefinedType arm above, and
        // InferIterableElementType (tried first, above) knows nothing about __reversed__.
        if (type is GenericType && TypeChecker.TryGetGenericHostCore(type, _symbolTable) is { } host)
        {
            var reversedMethod = ProtocolMembership.FindDunderInChain(
                host.Definition, DunderNames.Reversed);
            if (reversedMethod != null
                && (reversedMethod.IsGenerator || IterableElementDecider.IsRecognizedProducerType(reversedMethod.ReturnType)))
            {
                var unpeeled = IterableElementDecider.UnpeelProducerType(
                    reversedMethod.ReturnType, reversedMethod.IsGenerator);
                if (unpeeled != SemanticType.Unknown && unpeeled != SemanticType.Void)
                    return host.Substitute(unpeeled);
            }
        }

        return null;
    }

    /// <summary>
    /// The list-valued twin of <see cref="ProtocolMembership.FindDunderInChain"/>: the FIRST
    /// ancestor (nearest first) whose <c>OperatorMethods</c>/<c>ProtocolMethods</c> table registers
    /// <paramref name="dunderName"/>, or null. Needed wherever the dunder is resolved by OVERLOAD
    /// (the single-method chain walker only ever returns one candidate) — currently just
    /// <c>__getitem__</c> in <see cref="InferIndexAccessType"/>'s host-view arm (#1859).
    /// </summary>
    private static IReadOnlyList<FunctionSymbol>? FindOverloadsInChain(TypeSymbol? symbol, string dunderName)
    {
        for (var current = symbol; current != null; current = current.BaseType)
        {
            if (current.OperatorMethods.TryGetValue(dunderName, out var operatorOverloads))
                return operatorOverloads;
            if (current.ProtocolMethods.TryGetValue(dunderName, out var protocolOverloads))
                return protocolOverloads;
        }

        return null;
    }

    /// <summary>
    /// Infers the result type of an index access operation.
    /// Returns null if the type is not indexable.
    /// </summary>
    public SemanticType? InferIndexAccessType(SemanticType container, SemanticType index)
    {
        // T | None (C# nullable interop) exposes the underlying type's protocols, so indexing a
        // nullable yields the element type of T (a null receiver fails at runtime — Python-parity).
        // OptionalType (T?) is intentionally NOT unwrapped: it is strict and the ProtocolValidator
        // reports an actionable narrow/unwrap error instead.
        container = UnwrapNullable(container);

        // A user generic host's own __getitem__ (#1859), substituted through the receiver's own type
        // arguments — BEFORE the builtin-container TypeArguments[0] guess below, which otherwise
        // answers the receiver's own first type argument regardless of the declared return (b06:
        // declared str, guessed int32). Scoped to GenericType: a plain UserDefinedType host already
        // resolves correctly further down (identity substitution, so no separate arm is needed). The
        // lookup walks the BASE CHAIN so an INHERITED __getitem__ resolves like a declared one —
        // FindOverloadsInChain is the list-valued twin of ProtocolMembership.FindDunderInChain,
        // needed here (not there) because __getitem__ alone is resolved by overload against the
        // index argument's type.
        if (container is GenericType && TypeChecker.TryGetGenericHostCore(container, _symbolTable) is { } host)
        {
            if (FindOverloadsInChain(host.Definition, DunderNames.GetItem) is { } hostGetItemMethods)
            {
                var bestHostOverload = FindBestOverload(hostGetItemMethods, index, container);
                if (bestHostOverload != null)
                    return host.Substitute(bestHostOverload.ReturnType);
            }

            // A user generic host with no matching __getitem__ is not indexable this way — the
            // TypeArguments[0]/dict-value convention below is for BUILTIN containers only and must
            // never guess a USER declaration's element as its own first type argument.
            return null;
        }

        // Generic containers
        if (container is GenericType generic)
        {
            // For dict, indexing returns value type (second argument)
            if (generic.Name == BuiltinNames.Dict && generic.TypeArguments.Count > 1)
                return generic.TypeArguments[1];

            // For list/tuple, return element type (first argument)
            if (generic.TypeArguments.Count > 0)
                return generic.TypeArguments[0];
        }

        // Tuples
        if (container is TupleType tuple && tuple.ElementTypes.Count > 0)
        {
            return tuple.ElementTypes[0];
        }

        // Strings
        if (TypeChecker.OperandView(container) == SemanticType.Str)
        {
            return SemanticType.Str;
        }

        // Bytes - integer indexing returns int (b[0] → 104)
        if (container is UserDefinedType { Name: BuiltinNames.Bytes })
        {
            return SemanticType.Int;
        }

        // User-defined types with __getitem__
        TypeSymbol? typeSymbol = container switch
        {
            UserDefinedType udt => udt.Symbol,
            GenericType gt => gt.GenericDefinition,
            _ => null
        };

        if (typeSymbol != null &&
            (typeSymbol.OperatorMethods.TryGetValue(DunderNames.GetItem, out var getItemMethods) ||
             typeSymbol.ProtocolMethods.TryGetValue(DunderNames.GetItem, out getItemMethods)))
        {
            var bestOverload = FindBestOverload(getItemMethods, index, container);
            if (bestOverload != null)
                return bestOverload.ReturnType;
        }

        return null;
    }

    /// <summary>
    /// The user-declared, parameter-typed overloads of an indexing dunder (<c>__getitem__</c> /
    /// <c>__setitem__</c>) on <paramref name="container"/>, or null when the type declares none.
    /// Discovery-backed builtins register typeless protocol STUBS (<c>MakeDunderDict</c>: no
    /// parameters) for the same dunder names; those are not overloads a key can be matched
    /// against and are excluded, so a null answer means "no typed overload exists" for both a
    /// dict and an <c>int</c>, and the presence refusal stays with the ProtocolValidator (SPY0320).
    /// </summary>
    /// <param name="minParameterCount">
    /// The arity (self included) an overload needs to carry a key: 2 for <c>__getitem__</c>,
    /// 3 for <c>__setitem__</c>.
    /// </param>
    public IReadOnlyList<FunctionSymbol>? TypedIndexerOverloads(
        SemanticType container, string dunderName, int minParameterCount)
    {
        container = UnwrapNullable(container);
        TypeSymbol? typeSymbol = container switch
        {
            UserDefinedType udt => udt.Symbol,
            GenericType gt => gt.GenericDefinition,
            _ => null
        };
        if (typeSymbol == null)
            return null;

        if (!typeSymbol.OperatorMethods.TryGetValue(dunderName, out var overloads)
            && !typeSymbol.ProtocolMethods.TryGetValue(dunderName, out overloads))
        {
            return null;
        }

        var typed = overloads.Where(o => o.Parameters.Count >= minParameterCount).ToList();
        return typed.Count == 0 ? null : typed;
    }

    /// <summary>
    /// Selects the <c>__setitem__</c> overload whose KEY parameter (<c>Parameters[^2]</c> —
    /// <c>self, key, value</c>) accepts <paramref name="key"/> on <paramref name="container"/>, or
    /// null when none does. The store side is validated by the key alone at the target check
    /// (the stored value is type-checked afterwards against the selected overload's value
    /// parameter, see <see cref="IndexerValueParameterType"/>), which is why this is not
    /// <see cref="FindBestOverload"/>: that resolver matches the LAST parameter, which for a
    /// setter is the value. Betterness is exact-type first, then the unique accepting overload,
    /// then declaration order — deterministic, and the same <see cref="OperandAccepts"/> relation
    /// the getter side uses after <see cref="CloseOverReceiver"/> substitution.
    /// </summary>
    public FunctionSymbol? SelectSetItemOverloadByKey(
        IReadOnlyList<FunctionSymbol> overloads, SemanticType key, SemanticType container)
    {
        container = UnwrapNullable(container);
        FunctionSymbol? accepting = null;
        foreach (var candidate in overloads)
        {
            if (candidate.Parameters.Count < 3)
                continue;
            var keyType = CloseOverReceiver(candidate.Parameters[^2].Type, container);
            if (keyType.Equals(key))
                return candidate;
            if (accepting == null && OperandAccepts(keyType, key))
                accepting = candidate;
        }
        return accepting;
    }

    /// <summary>
    /// The value parameter type of a selected <c>__setitem__</c> overload, closed over the
    /// receiver's type arguments (a generic <c>Grid[T]</c> storing <c>v: T</c> on a
    /// <c>Grid[int]</c> stores <c>int</c>).
    /// </summary>
    public SemanticType IndexerValueParameterType(FunctionSymbol setItemOverload, SemanticType container)
        => CloseOverReceiver(setItemOverload.Parameters[^1].Type, UnwrapNullable(container));

    /// <summary>
    /// Renders the non-self parameter lists of indexing-dunder overloads for a diagnostic, e.g.
    /// <c>(k: int32), (k: str)</c>.
    /// </summary>
    public static string DescribeIndexerOverloads(IReadOnlyList<FunctionSymbol> overloads)
        => string.Join(", ", overloads.Select(o =>
            "(" + string.Join(", ", o.Parameters.Skip(1)
                .Select(p => $"{p.Name}: {p.Type.GetDisplayName()}")) + ")"));

    /// <summary>
    /// Infers the element/value type produced by a CLR type's parameterized indexer
    /// (<c>this[...]</c> getter) on a <em>closed</em> CLR type. Used for discovery-backed
    /// types whose indexer return type differs from the standard list/dict shape — e.g.
    /// <c>collections.Counter&lt;T&gt;</c> whose indexer returns <c>int</c> (a count) rather
    /// than <c>T</c>, or <c>ChainMap&lt;K,V&gt;</c> whose indexer returns the closed <c>V</c>.
    /// Because the supplied type is closed, the property type is already substituted.
    /// Returns null when the type exposes no readable indexer.
    /// </summary>
    public SemanticType? InferClrIndexerReturnType(System.Type closedClrType, System.Type? keyClrType = null)
    {
        var indexers = closedClrType.GetProperties()
            .Where(p => p.GetIndexParameters().Length > 0 && p.GetGetMethod() != null)
            .ToArray();

        if (indexers.Length == 0)
            return null;

        System.Reflection.PropertyInfo? indexer;
        if (keyClrType != null && indexers.Length > 1)
        {
            indexer = indexers.FirstOrDefault(p =>
                p.GetIndexParameters()[0].ParameterType.IsAssignableFrom(keyClrType))
                ?? indexers[0];
        }
        else
        {
            indexer = indexers[0];
        }

        var mapped = _clrTypeMapper.Value.MapPropertyType(indexer);
        return mapped is UnknownType ? null : mapped;
    }

    /// <summary>
    /// Infers the result type of a membership test (in/not in).
    /// Always returns Bool if valid, null if not.
    /// </summary>
    public SemanticType? InferMembershipType(SemanticType container, SemanticType element)
    {
        // Membership test always returns bool (validation is separate)
        return SemanticType.Bool;
    }

    /// <summary>
    /// Infers the result type of len() call.
    /// Always returns Int if the type supports len.
    /// </summary>
    public SemanticType? InferLenType(SemanticType target)
    {
        // len() always returns int
        return SemanticType.Int;
    }

    /// <summary>
    /// Infers the result type of hash() call.
    /// Always returns Int — every object supports GetHashCode().
    /// </summary>
    public SemanticType? InferHashType(SemanticType target)
    {
        return SemanticType.Int;
    }

    #endregion

    #region Helper Methods


    /// <summary>
    /// The recorded type of a <c>**</c>. An integer pair is answered by the ONE classification that
    /// also picks the emitted <c>CheckedIntPow</c> overload (<see cref="IntegerPowerRules"/>), so
    /// the recorded type IS that overload's CLR return type (#1700); any float/decimal operand
    /// makes it <c>float64</c>.
    /// </summary>
    /// <remarks>
    /// Deliberately NOT <see cref="InferNumericResultType"/>: <c>**</c> is a call, not a predefined
    /// operator, so binary numeric promotion is the wrong rule for it — promotion answers
    /// <c>null</c> for <c>(int32, uint64)</c> (no C# operator) while <c>CheckedIntPow(long, ulong)</c>
    /// binds and returns <c>long</c>.
    /// </remarks>
    private static SemanticType InferPowerResultType(SemanticType left, SemanticType right)
    {
        if (TypeUtils.IsInteger(left) && TypeUtils.IsInteger(right))
            return IntegerPowerRules.Classify(left, right)?.ResultType ?? ApplyIntegerFloor(left);
        return IsFloat32Arithmetic(left, right) ? SemanticType.Float32 : SemanticType.Double;
    }

    /// <summary>
    /// The spec's float32 row (<c>arithmetic_operators.md</c>: "Any <c>float32</c> (no
    /// <c>float64</c>/<c>decimal</c>) → <c>float32</c>"): the two numeric operands promote to
    /// <c>float32</c>. The ONE predicate behind the <c>/</c> and <c>**</c> result types and the
    /// <see cref="OperatorLoweringKind.Float32Pow"/> classification, so the recorded type and the
    /// emitted computation are one decision (#2189). <c>+ - * // %</c> already reach float32
    /// through <see cref="InferNumericResultType"/>, which this reads.
    /// </summary>
    internal static bool IsFloat32Arithmetic(SemanticType left, SemanticType right)
        => !PrimitiveCatalog.IsDecimal(left) && !PrimitiveCatalog.IsDecimal(right)
            && InferNumericResultType(left, right) == SemanticType.Float32;

    private static SemanticType? InferNumericResultType(SemanticType left, SemanticType right)
    {
        var promoted = PrimitiveCatalog.GetPromotedType(left, right);
        return promoted != null ? ApplyIntegerFloor(promoted) : null;
    }

    /// <summary>
    /// The result width of a <c>//</c> or <c>%</c> whose promoted operand type is
    /// <c>uint32</c>: <c>int64</c>, because those two operators are lowered to
    /// <c>Builtins.FloorDiv</c>/<c>FloorMod</c> CALLS and the overload set is
    /// {<c>int</c>, <c>long</c>, <c>ulong</c>, <c>float</c>, <c>double</c>} — there is no
    /// <c>uint</c> arm, and C# binds the <c>(long, long)</c> one (§12.6.4.7 makes a signed
    /// conversion target beat an unsigned one). Verified by compiling that overload set against
    /// a <c>uint</c> pair: the call's type is <c>System.Int64</c>. Recording <c>uint32</c> was a
    /// type the emitter could not honor — <c>q: uint32 = a // b</c> was SPY0908/CS0266 (#1666).
    /// <para>
    /// Every other width already agrees with its overload: the narrow widths are floored to
    /// <c>int</c> by <see cref="ApplyIntegerFloor"/> and bind <c>(int, int)</c>; <c>int64</c> and
    /// <c>uint64</c> have their own overloads (the <c>ulong</c> one from #1662).
    /// </para>
    /// </summary>
    private static SemanticType? ApplyFlooredCallWidth(SemanticType? promoted)
        => promoted == SemanticType.UInt ? SemanticType.Long : promoted;

    // C# promotes all narrow integers (int8, int16, uint8, uint16) to int in
    // arithmetic, bitwise, and unary operations.  Match that so the checker's
    // result type agrees with what the CLR actually produces (#1666).
    // Internal because <see cref="IntegerPowerRules"/> applies the same floor to the width it
    // classifies — one floor, not two.
    internal static SemanticType ApplyIntegerFloor(SemanticType type)
    {
        if (type == SemanticType.SByte || type == SemanticType.Byte
            || type == SemanticType.Short || type == SemanticType.UShort)
            return SemanticType.Int;
        return type;
    }

    /// <summary>
    /// The CLR identity a semantic type resolves to — a primitive's mapped type, a declared or
    /// discovered class's <see cref="TypeSymbol.ClrType"/>, or a constructed generic closed over its
    /// arguments' identities (the open definition when an argument has none). Internal so the
    /// checker's truth-position classifier asks the SAME resolver operator discovery uses, rather
    /// than keeping a second, name-keyed answer for which generics are sized (#1933).
    /// </summary>
    internal Type? GetClrType(SemanticType type)
    {
        return type switch
        {
            BuiltinType builtin => builtin.ClrType,
            UserDefinedType udt => udt.Symbol?.ClrType,
            GenericType generic => TryConstructClosedGeneric(generic),
            _ => null
        };
    }

    private Type? TryConstructClosedGeneric(GenericType generic)
        => Discovery.ClrTypeHelper.TryConstructClosedGeneric(Visibility, generic, GetClrType);

    /// <summary>
    /// Recursively unwraps <see cref="NullableType"/> (C# nullable interop) wrappers for
    /// container/protocol-position inference (indexing, iteration). <see cref="OptionalType"/>
    /// is deliberately NOT unwrapped — T? is strict and must be narrowed/unwrapped explicitly.
    /// Not applied to general assignability.
    /// </summary>
    private static SemanticType UnwrapNullable(SemanticType type) => type switch
    {
        NullableType nt => UnwrapNullable(nt.UnderlyingType),
        _ => type
    };

    private Type? GetIteratorElementType(Type clrType)
    {
        var currentType = clrType;
        while (currentType != null)
        {
            if (currentType.IsGenericType &&
                currentType.GetGenericTypeDefinition().FullName == "Sharpy.Iterator`1")
            {
                return currentType.GetGenericArguments()[0];
            }
            currentType = currentType.BaseType;
        }
        return null;
    }

    /// <summary>
    /// Extracts the element type T from a CLR type implementing IEnumerable&lt;T&gt;.
    /// Returns null if the type does not implement IEnumerable&lt;T&gt;.
    /// </summary>
    private static Type? GetIEnumerableElementType(Type clrType)
    {
        // Check interfaces implemented by the type for IEnumerable<T>
        foreach (var iface in clrType.GetInterfaces())
        {
            if (iface.IsGenericType &&
                iface.GetGenericTypeDefinition() == typeof(System.Collections.Generic.IEnumerable<>))
            {
                return iface.GetGenericArguments()[0];
            }
        }
        return null;
    }


    internal static string? BinaryOperatorToDunder(BinaryOperator op)
    {
        return op switch
        {
            BinaryOperator.Add => DunderNames.Add,
            BinaryOperator.Subtract => DunderNames.Sub,
            BinaryOperator.Multiply => DunderNames.Mul,
            BinaryOperator.Divide => DunderNames.Div,
            BinaryOperator.Modulo => DunderNames.Mod,
            BinaryOperator.MatMul => DunderNames.MatMul,
            BinaryOperator.BitwiseAnd => DunderNames.And,
            BinaryOperator.BitwiseOr => DunderNames.Or,
            BinaryOperator.BitwiseXor => DunderNames.Xor,
            BinaryOperator.LeftShift => DunderNames.LShift,
            BinaryOperator.RightShift => DunderNames.RShift,
            BinaryOperator.Equal => DunderNames.Eq,
            BinaryOperator.NotEqual => DunderNames.Ne,
            BinaryOperator.LessThan => DunderNames.Lt,
            BinaryOperator.LessThanOrEqual => DunderNames.Le,
            BinaryOperator.GreaterThan => DunderNames.Gt,
            BinaryOperator.GreaterThanOrEqual => DunderNames.Ge,
            _ => null
        };
    }

    internal static string? UnaryOperatorToDunder(UnaryOperator op)
    {
        return op switch
        {
            UnaryOperator.Plus => DunderNames.Pos,
            UnaryOperator.Minus => DunderNames.Neg,
            UnaryOperator.BitwiseNot => DunderNames.Invert,
            _ => null
        };
    }

    internal static string? BinaryOperatorToClrMethod(BinaryOperator op)
    {
        return op switch
        {
            BinaryOperator.Add => "op_Addition",
            BinaryOperator.Subtract => "op_Subtraction",
            BinaryOperator.Multiply => "op_Multiply",
            BinaryOperator.Divide => "op_Division",
            BinaryOperator.Modulo => "op_Modulus",
            BinaryOperator.BitwiseAnd => "op_BitwiseAnd",
            BinaryOperator.BitwiseOr => "op_BitwiseOr",
            BinaryOperator.BitwiseXor => "op_ExclusiveOr",
            BinaryOperator.LeftShift => "op_LeftShift",
            BinaryOperator.RightShift => "op_RightShift",
            BinaryOperator.Equal => "op_Equality",
            BinaryOperator.NotEqual => "op_Inequality",
            BinaryOperator.LessThan => "op_LessThan",
            BinaryOperator.LessThanOrEqual => "op_LessThanOrEqual",
            BinaryOperator.GreaterThan => "op_GreaterThan",
            BinaryOperator.GreaterThanOrEqual => "op_GreaterThanOrEqual",
            _ => null
        };
    }

    internal static string? UnaryOperatorToClrMethod(UnaryOperator op)
    {
        return op switch
        {
            UnaryOperator.Plus => "op_UnaryPlus",
            UnaryOperator.Minus => "op_UnaryNegation",
            UnaryOperator.BitwiseNot => "op_OnesComplement",
            UnaryOperator.Not => "op_LogicalNot",
            _ => null
        };
    }

    #endregion

    /// <summary>
    /// Checks whether a SemanticType represents an enum type.
    /// Handles both fully-resolved types (Symbol.TypeKind == Enum) and partially-resolved
    /// types from cross-module imports where Symbol may be null. In the latter case,
    /// falls back to looking up the type name in the SymbolTable.
    /// </summary>
    internal static bool IsEnumType(SemanticType type, IGlobalSymbolTable symbolTable)
    {
        if (type is not UserDefinedType udt)
            return false;

        // Fast path: Symbol is already resolved with TypeKind
        if (udt.Symbol is { TypeKind: TypeKind.Enum })
            return true;

        // Cross-module fallback: ModuleLoader creates UserDefinedType without Symbol
        // for field types in imported classes. Look up the type name in the SymbolTable
        // to resolve the actual TypeKind.
        if (udt.Symbol == null && udt.Name != null)
        {
            var symbol = symbolTable.Lookup(udt.Name);
            if (symbol is TypeSymbol { TypeKind: TypeKind.Enum })
                return true;
        }

        return false;
    }
}
