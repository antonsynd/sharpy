using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates operator usage in Sharpy code:
/// - Binary operators (+, -, *, /, ==, etc.)
/// - Unary operators (-, +, not, ~)
/// - Augmented assignment operators (+=, -=, etc.)
///
/// Post-pass validation of operator usage. TypeInferenceService handles
/// type inference during type-checking; this validator catches additional
/// constraint violations after types are resolved.
/// </summary>
internal class OperatorValidator : ValidatingAstWalker
{
    public override string Name => "OperatorValidator";
    public override int Order => 501; // After ProtocolValidator (500)

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        _logger = context.Logger;
        _logger.LogDebug("Starting operator validation");
        base.Validate(module, context);
    }

    public override void VisitBinaryOp(BinaryOp node)
    {
        ValidateOperatorSite(OperatorSite.Of(node));
        if (MutationSwitch.On(89)) base.VisitBinaryOp(node);
    }

    /// <summary>
    /// Every link of a comparison chain is validated as its binary twin (P93 D3, #2648): an <c>==</c>
    /// link draws the SPY0402 its binary form draws, at the twin's position (owner ruling, #2648 comment
    /// 6865267508: a link is refused as its twin).
    /// </summary>
    public override void VisitComparisonChain(ComparisonChain node)
    {
        foreach (var link in OperatorSite.LinksOf(node))
            ValidateOperatorSite(link);
        if (MutationSwitch.On(90)) base.VisitComparisonChain(node);
    }

    public override void VisitUnaryOp(UnaryOp node)
    {
        ValidateUnaryOp(node);
        if (MutationSwitch.On(91)) base.VisitUnaryOp(node);
    }

    public override void VisitAssignment(Assignment node)
    {
        if (MutationSwitch.On(92)) base.VisitAssignment(node);
    }

    /// <summary>The operator constraints of one operator site — a binary operator or a chain link.</summary>
    private void ValidateOperatorSite(OperatorSite site)
    {
        var leftType = Context.SemanticInfo.GetExpressionType(site.Left);
        var rightType = Context.SemanticInfo.GetExpressionType(site.Right);

        if (leftType == null || rightType == null)
            return;
        if (leftType is UnknownType || rightType is UnknownType)
            return;

        // Validate specific operators
        switch (site.Operator)
        {
            case BinaryOperator.NullCoalesce:
                ValidateNullCoalesce(site, leftType, rightType);
                break;

            case BinaryOperator.And:
            case BinaryOperator.Or:
            case BinaryOperator.Is:
            case BinaryOperator.IsNot:
            case BinaryOperator.In:
            case BinaryOperator.NotIn:
                // These are always valid
                break;

            default:
                // For arithmetic, comparison, and bitwise operators,
                // validate that the types support the operation
                ValidateArithmeticOrComparisonOp(site, leftType, rightType);
                break;
        }
    }

    /// <summary>
    /// Checks whether an error has already been reported at the given position.
    /// Used to avoid duplicate diagnostics when the TypeChecker has already reported
    /// an operator error (SPY0222) during type inference — this validator should not
    /// re-report it as SPY0402.
    /// </summary>
    private bool HasErrorAtPosition(int? line, int? column)
    {
        if (line == null && column == null)
            return false;
        var errors = Context.Diagnostics.GetErrors();
        for (int i = 0; i < errors.Count; i++)
        {
            if (errors[i].Line == line && errors[i].Column == column)
                return true;
        }
        return false;
    }

    private void ValidateNullCoalesce(OperatorSite site, SemanticType leftType, SemanticType rightType)
    {
        // No HasErrorAtPosition guard here: this validator provides a more specific
        // diagnostic (SPY0403: "must be nullable") than the TypeChecker's generic
        // SPY0222 ("does not support operator ??"). Both may fire but the specific
        // one is more actionable for the user.
        if (leftType is not NullableType and not OptionalType)
        {
            AddError(
                $"Left operand of null coalescing operator must be nullable, but got '{leftType.GetDisplayName()}'",
                site.Line, site.Column, code: DiagnosticCodes.Validation.InvalidNullCoalesce,
                span: site.Span);
        }
    }

    private void ValidateArithmeticOrComparisonOp(OperatorSite site, SemanticType leftType, SemanticType rightType)
    {
        var dunderName = BinaryOperatorToDunder(site.Operator);
        if (dunderName == null)
            return;

        // Check if operator is supported by the left type
        if (!SupportsOperator(leftType, dunderName))
        {
            // Operators with no native C# operator (currently `@` matmul) can be provided by a
            // named CLR instance method (e.g. NdArray.MatMul) that SupportsOperator cannot see —
            // it only inspects dunder tables. The inference service resolves that path, so treat
            // a successful inference as support.
            if (site.Operator == BinaryOperator.MatMul
                && Context.TypeInference != null
                && Context.TypeInference.InferBinaryOpType(site.Operator, leftType, rightType) != null)
                return;

            // C# NullableType (T?, the loose interop form) supports comparison/equality operators
            // via C#'s lifted operators — `int? == int` is valid (#947). The inference service is
            // the authority on whether the underlying types compare, so defer to it; this keeps
            // genuinely incompatible nullable comparisons (e.g. unrelated underlying types) erroring.
            // OptionalType (Sharpy T?) is deliberately excluded — it must be narrowed/unwrapped first.
            if (IsComparisonOperator(site.Operator)
                && (leftType is NullableType || rightType is NullableType)
                && Context.TypeInference != null
                && Context.TypeInference.InferBinaryOpType(site.Operator, leftType, rightType) != null)
                return;

            // Enum types support comparison operators natively (backed by integers in C#)
            if (IsEnumType(leftType) && IsComparisonOperator(site.Operator))
                return;

            // A reflected user comparison (#1719): the dunder is on the RIGHT operand's type and
            // inference selected it — supported by python3's reflected rule.
            if (IsComparisonOperator(site.Operator)
                && Context.TypeInference != null
                && Context.TypeInference.IsReflectedUserComparison(site.Operator, leftType, rightType))
                return;

            // Tuple equality and CLR Equals-based equality (==/!= on types that implement
            // Equals/IEquatable but define no op_Equality) are resolved by the inference service
            // to an EqualsCall lowering. Reference-type ==/!= None is resolved to a NoneCheck
            // (null pattern) lowering (#901), and ==/!= None on a CLR reference type to the native
            // `== (T?)null` that runs its operator (#2238). Those are genuinely supported, so don't emit
            // SPY0402 — but only for these specific cases, to preserve the error for user-defined types
            // (and generics) that lack __eq__ entirely (#886), and for value-type == None (SPY0222).
            if (site.Operator is BinaryOperator.Equal or BinaryOperator.NotEqual
                && Context.TypeInference != null
                && (Context.TypeInference.GetBinaryOpLowering(site.Operator, leftType, rightType)
                        is BinaryOpLowering.EqualsCallInstance or BinaryOpLowering.EqualsCallStatic
                            or BinaryOpLowering.NoneCheck or BinaryOpLowering.EqualityComparerDefault
                    || Context.TypeInference.IsClrReferenceNoneEquality(site.Operator, leftType, rightType)))
            {
                return;
            }

            // Check if it's a comparison operator - primitives and constrained type parameters support these
            if (!IsComparisonOperator(site.Operator) || !IsPrimitiveType(leftType))
            {
                // Type parameters with IComparable constraint support comparison operators,
                // and all type parameters support equality (== / !=)
                if (IsTypeParameterOperatorAllowed(site.Operator, leftType, rightType))
                    return;

                if (!HasErrorAtPosition(site.Line, site.Column))
                {
                    AddError(
                        $"Type '{leftType.GetDisplayName()}' does not support operator '{OperatorToString(site.Operator)}' with right operand of type '{rightType.GetDisplayName()}'",
                        site.Line, site.Column, code: DiagnosticCodes.Validation.UnsupportedOperator,
                        span: site.Span);
                }
            }
        }
    }

    private static bool IsTypeParameterOperatorAllowed(BinaryOperator op, SemanticType leftType, SemanticType rightType)
    {
        var typeParam = leftType as TypeParameterType ?? rightType as TypeParameterType;
        if (typeParam == null)
            return false;

        // Equality operators are always allowed for type parameters
        if (op is BinaryOperator.Equal or BinaryOperator.NotEqual)
            return true;

        // Comparison operators require IComparable constraint
        if (op is BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
            or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual)
        {
            foreach (var constraint in typeParam.Constraints)
            {
                if (constraint is TypeConstraint tc && tc.Type.Name.Contains("Comparable", StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }

    private void ValidateUnaryOp(UnaryOp unaryOp)
    {
        var operandType = Context.SemanticInfo.GetExpressionType(unaryOp.Operand);
        if (operandType == null || operandType is UnknownType)
            return;

        // 'not' is always valid
        if (unaryOp.Operator == UnaryOperator.Not)
            return;

        var dunderName = UnaryOperatorToDunder(unaryOp.Operator);
        if (dunderName == null)
            return;

        if (!SupportsOperator(operandType, dunderName))
        {
            if (!HasErrorAtPosition(unaryOp.LineStart, unaryOp.ColumnStart))
            {
                AddError(
                    $"Type '{operandType.GetDisplayName()}' does not support unary operator '{OperatorToString(unaryOp.Operator)}'",
                    unaryOp.LineStart, unaryOp.ColumnStart, code: DiagnosticCodes.Validation.UnsupportedOperator,
                    span: unaryOp.Span);
            }
        }
    }

    /// <summary>
    /// Own and inherited declarations of an operator dunder, or of its equality complement (the
    /// emitter synthesizes <c>!=</c> from <c>__eq__</c> and vice versa) — the ONE operator-dunder
    /// lookup, shared with inference and the operand seam (#1719).
    /// </summary>
    private static bool DeclaresOperator(TypeSymbol symbol, string dunderName)
    {
        if (TypeInferenceService.CollectOperatorOverloads(symbol, dunderName).Count > 0)
            return true;
        return TypeInferenceService.EqualityComplementDunder(dunderName) is { } complement
            && TypeInferenceService.CollectOperatorOverloads(symbol, complement).Count > 0;
    }

    private bool SupportsOperator(SemanticType type, string dunderName)
    {
        type = TypeChecker.OperandView(type);

        // String supports concatenation and comparison (check first, before BuiltinType)
        if (type == SemanticType.Str)
        {
            return dunderName is DunderNames.Add or DunderNames.Mul or DunderNames.Eq or DunderNames.Ne or DunderNames.Lt or DunderNames.Le or DunderNames.Gt or DunderNames.Ge;
        }

        // Bytes supports concatenation, repetition, equality, comparison, and containment
        if (type is UserDefinedType { Name: BuiltinNames.Bytes })
        {
            return dunderName is DunderNames.Add or DunderNames.Mul or DunderNames.Eq or DunderNames.Ne or DunderNames.Lt or DunderNames.Le or DunderNames.Gt or DunderNames.Ge or DunderNames.Contains;
        }

        // Builtin numeric types support arithmetic operations
        if (type is BuiltinType)
        {
            return dunderName switch
            {
                // Arithmetic - supported by int, float, etc.
                DunderNames.Add or DunderNames.Sub or DunderNames.Mul or DunderNames.Div or DunderNames.Mod
                    => TypeUtils.IsNumeric(type),
                // Bitwise - supported by all integer types
                DunderNames.And or DunderNames.Or or DunderNames.Xor or DunderNames.LShift or DunderNames.RShift
                    => TypeUtils.IsInteger(type),
                // Unary
                DunderNames.Neg or DunderNames.Pos => TypeUtils.IsNumeric(type),
                DunderNames.Invert => TypeUtils.IsInteger(type),
                // Comparison - supported by all primitives
                DunderNames.Eq or DunderNames.Ne or DunderNames.Lt or DunderNames.Le or DunderNames.Gt or DunderNames.Ge => true,
                _ => false
            };
        }

        // OptionalType (Sharpy T?) — Optional<T> defines operator == and operator !=
        if (type is OptionalType)
        {
            return dunderName is DunderNames.Eq or DunderNames.Ne;
        }

        // Generic types — check TypeSymbol metadata (populated by discovery)
        if (type is GenericType generic)
        {
            var typeSymbol = Context.Builtins.GetType(generic.Name);
            if (typeSymbol != null)
            {
                return DeclaresOperator(typeSymbol, dunderName);
            }
            // Fallback for user-defined generic types with GenericDefinition
            if (generic.GenericDefinition != null)
            {
                return DeclaresOperator(generic.GenericDefinition, dunderName);
            }
            return false;
        }

        // User-defined types
        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            // Operator methods (own AND inherited, #1719) and the equality complement.
            if (DeclaresOperator(udt.Symbol, dunderName))
                return true;

            // Check protocol methods
            if (udt.Symbol.ProtocolMethods.ContainsKey(dunderName))
                return true;

            // Check regular methods
            if (udt.Symbol.Methods.Any(m => m.Name == dunderName))
                return true;

            // Fall back to CLR operator discovery for discovered stdlib types
            // (e.g., Sharpy.Timedelta defines op_UnaryNegation which maps to __neg__).
            if (udt.Symbol.ClrType != null && ClrTypeHasOperator(udt.Symbol.ClrType, dunderName))
                return true;
        }

        return false;
    }

    private static bool ClrTypeHasOperator(Type clrType, string dunderName)
    {
        var clrMethodName = DunderToClrOperatorMethod(dunderName);
        if (clrMethodName == null)
            return false;

        var methods = clrType.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        foreach (var method in methods)
        {
            if (method.Name == clrMethodName)
                return true;
        }
        return false;
    }

    private static string? DunderToClrOperatorMethod(string dunderName) => dunderName switch
    {
        DunderNames.Add => "op_Addition",
        DunderNames.Sub => "op_Subtraction",
        DunderNames.Mul => "op_Multiply",
        DunderNames.Div => "op_Division",
        DunderNames.Mod => "op_Modulus",
        DunderNames.And => "op_BitwiseAnd",
        DunderNames.Or => "op_BitwiseOr",
        DunderNames.Xor => "op_ExclusiveOr",
        DunderNames.LShift => "op_LeftShift",
        DunderNames.RShift => "op_RightShift",
        DunderNames.Eq => "op_Equality",
        DunderNames.Ne => "op_Inequality",
        DunderNames.Lt => "op_LessThan",
        DunderNames.Le => "op_LessThanOrEqual",
        DunderNames.Gt => "op_GreaterThan",
        DunderNames.Ge => "op_GreaterThanOrEqual",
        DunderNames.Neg => "op_UnaryNegation",
        DunderNames.Pos => "op_UnaryPlus",
        DunderNames.Invert => "op_OnesComplement",
        _ => null
    };

    private bool IsPrimitiveType(SemanticType type)
    {
        return type is BuiltinType || TypeChecker.OperandView(type) == SemanticType.Str;
    }

    /// <summary>
    /// Checks whether a SemanticType represents an enum type.
    /// Handles both fully-resolved types (Symbol.TypeKind == Enum) and partially-resolved
    /// types from cross-module imports where Symbol may be null.
    /// </summary>
    private bool IsEnumType(SemanticType type)
    {
        if (type is not UserDefinedType udt)
            return false;

        // Fast path: Symbol is already resolved with TypeKind
        if (udt.Symbol is { TypeKind: TypeKind.Enum })
            return true;

        // Cross-module fallback: ModuleLoader creates UserDefinedType without Symbol
        // for field types in imported classes. Look up the type name in the SymbolTable.
        if (udt.Symbol == null && udt.Name != null)
        {
            var symbol = Context.SymbolTable.Lookup(udt.Name);
            if (symbol is TypeSymbol { TypeKind: TypeKind.Enum })
                return true;
        }

        return false;
    }

    private bool IsComparisonOperator(BinaryOperator op)
    {
        return op is BinaryOperator.Equal or BinaryOperator.NotEqual
            or BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
            or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual;
    }

    private string? BinaryOperatorToDunder(BinaryOperator op)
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

    private string? UnaryOperatorToDunder(UnaryOperator op)
    {
        return op switch
        {
            UnaryOperator.Minus => DunderNames.Neg,
            UnaryOperator.Plus => DunderNames.Pos,
            UnaryOperator.BitwiseNot => DunderNames.Invert,
            _ => null
        };
    }

    private string OperatorToString(BinaryOperator op)
    {
        return op switch
        {
            BinaryOperator.Add => "+",
            BinaryOperator.Subtract => "-",
            BinaryOperator.Multiply => "*",
            BinaryOperator.Divide => "/",
            BinaryOperator.FloorDivide => "//",
            BinaryOperator.Modulo => "%",
            BinaryOperator.Power => "**",
            BinaryOperator.BitwiseAnd => "&",
            BinaryOperator.BitwiseOr => "|",
            BinaryOperator.BitwiseXor => "^",
            BinaryOperator.LeftShift => "<<",
            BinaryOperator.RightShift => ">>",
            BinaryOperator.MatMul => "@",
            BinaryOperator.Equal => "==",
            BinaryOperator.NotEqual => "!=",
            BinaryOperator.LessThan => "<",
            BinaryOperator.LessThanOrEqual => "<=",
            BinaryOperator.GreaterThan => ">",
            BinaryOperator.GreaterThanOrEqual => ">=",
            _ => op.ToString()
        };
    }

    private string OperatorToString(UnaryOperator op)
    {
        return op switch
        {
            UnaryOperator.Minus => "-",
            UnaryOperator.Plus => "+",
            UnaryOperator.Not => "not",
            UnaryOperator.BitwiseNot => "~",
            _ => op.ToString()
        };
    }

}
