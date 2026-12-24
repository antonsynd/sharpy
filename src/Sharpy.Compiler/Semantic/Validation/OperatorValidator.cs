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
        using var orderProbe25 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:26");
        orderProbe25.At(27);
        _logger = context.Logger;
        orderProbe25.At(28);
        _logger.LogDebug("Starting operator validation");
        orderProbe25.At(29);
        base.Validate(module, context);
    }

    public override void VisitBinaryOp(BinaryOp node)
    {
        using var orderProbe32 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:33");
        orderProbe32.At(34);
        ValidateOperatorSite(OperatorSite.Of(node));
        orderProbe32.At(35);
        base.VisitBinaryOp(node);
    }

    /// <summary>
    /// Every link of a comparison chain is validated as its binary twin (P93 D3, #2648): an <c>==</c>
    /// link draws the SPY0402 its binary form draws, at the twin's position (owner ruling, #2648 comment
    /// 6865267508: a link is refused as its twin).
    /// </summary>
    public override void VisitComparisonChain(ComparisonChain node)
    {
        using var orderProbe43 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:44");
        orderProbe43.At(45);
        foreach (var link in OperatorSite.LinksOf(node))
            ValidateOperatorSite(link);
        orderProbe43.At(47);
        base.VisitComparisonChain(node);
    }

    public override void VisitUnaryOp(UnaryOp node)
    {
        using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:51");
        orderProbe50.At(52);
        ValidateUnaryOp(node);
        orderProbe50.At(53);
        base.VisitUnaryOp(node);
    }

    public override void VisitAssignment(Assignment node)
    {
        base.VisitAssignment(node);
    }

    /// <summary>The operator constraints of one operator site — a binary operator or a chain link.</summary>
    private void ValidateOperatorSite(OperatorSite site)
    {
        using var orderProbe62 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:63");
        orderProbe62.At(64);
        var leftType = Context.SemanticInfo.GetExpressionType(site.Left);
        orderProbe62.At(65);
        var rightType = Context.SemanticInfo.GetExpressionType(site.Right);

        orderProbe62.At(67);
        if (leftType == null || rightType == null)
            return;
        orderProbe62.At(69);
        if (leftType is UnknownType || rightType is UnknownType)
            return;

        // Validate specific operators
        orderProbe62.At(73);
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
        using var orderProbe102 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:103");
        orderProbe102.At(104);
        if (line == null && column == null)
            return false;
        orderProbe102.At(106);
        var errors = Context.Diagnostics.GetErrors();
        orderProbe102.At(107);
        for (int i = 0; i < errors.Count; i++)
        {
            if (errors[i].Line == line && errors[i].Column == column)
                return true;
        }
        orderProbe102.At(112);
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
        using var orderProbe130 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:131");
        orderProbe130.At(132);
        var dunderName = BinaryOperatorToDunder(site.Operator);
        orderProbe130.At(133);
        if (dunderName == null)
            return;

        // Check if operator is supported by the left type
        orderProbe130.At(137);
        if (!SupportsOperator(leftType, dunderName))
        {
            using var orderProbe137 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:138");
            // Operators with no native C# operator (currently `@` matmul) can be provided by a
            // named CLR instance method (e.g. NdArray.MatMul) that SupportsOperator cannot see —
            // it only inspects dunder tables. The inference service resolves that path, so treat
            // a successful inference as support.
            orderProbe137.At(143);
            if (site.Operator == BinaryOperator.MatMul
                && Context.TypeInference != null
                && Context.TypeInference.InferBinaryOpType(site.Operator, leftType, rightType) != null)
                return;

            // C# NullableType (T?, the loose interop form) supports comparison/equality operators
            // via C#'s lifted operators — `int? == int` is valid (#947). The inference service is
            // the authority on whether the underlying types compare, so defer to it; this keeps
            // genuinely incompatible nullable comparisons (e.g. unrelated underlying types) erroring.
            // OptionalType (Sharpy T?) is deliberately excluded — it must be narrowed/unwrapped first.
            orderProbe137.At(153);
            if (IsComparisonOperator(site.Operator)
                && (leftType is NullableType || rightType is NullableType)
                && Context.TypeInference != null
                && Context.TypeInference.InferBinaryOpType(site.Operator, leftType, rightType) != null)
                return;

            // Enum types support comparison operators natively (backed by integers in C#)
            orderProbe137.At(160);
            if (IsEnumType(leftType) && IsComparisonOperator(site.Operator))
                return;

            // A reflected user comparison (#1719): the dunder is on the RIGHT operand's type and
            // inference selected it — supported by python3's reflected rule.
            orderProbe137.At(165);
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
            orderProbe137.At(177);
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
            orderProbe137.At(188);
            if (!IsComparisonOperator(site.Operator) || !IsPrimitiveType(leftType))
            {
                using var orderProbe188 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:189");
                // Type parameters with IComparable constraint support comparison operators,
                // and all type parameters support equality (== / !=)
                orderProbe188.At(192);
                if (IsTypeParameterOperatorAllowed(site.Operator, leftType, rightType))
                    return;

                orderProbe188.At(195);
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
        using var orderProbe206 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:207");
        orderProbe206.At(208);
        var typeParam = leftType as TypeParameterType ?? rightType as TypeParameterType;
        orderProbe206.At(209);
        if (typeParam == null)
            return false;

        // Equality operators are always allowed for type parameters
        orderProbe206.At(213);
        if (op is BinaryOperator.Equal or BinaryOperator.NotEqual)
            return true;

        // Comparison operators require IComparable constraint
        orderProbe206.At(217);
        if (op is BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
            or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual)
        {
            foreach (var constraint in typeParam.Constraints)
            {
                if (constraint is TypeConstraint tc && tc.Type.Name.Contains("Comparable", StringComparison.Ordinal))
                    return true;
            }
        }

        orderProbe206.At(227);
        return false;
    }

    private void ValidateUnaryOp(UnaryOp unaryOp)
    {
        using var orderProbe230 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:231");
        orderProbe230.At(232);
        var operandType = Context.SemanticInfo.GetExpressionType(unaryOp.Operand);
        orderProbe230.At(233);
        if (operandType == null || operandType is UnknownType)
            return;

        // 'not' is always valid
        orderProbe230.At(237);
        if (unaryOp.Operator == UnaryOperator.Not)
            return;

        orderProbe230.At(240);
        var dunderName = UnaryOperatorToDunder(unaryOp.Operator);
        orderProbe230.At(241);
        if (dunderName == null)
            return;

        orderProbe230.At(244);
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
        using var orderProbe261 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:262");
        orderProbe261.At(263);
        if (TypeInferenceService.CollectOperatorOverloads(symbol, dunderName).Count > 0)
            return true;
        orderProbe261.At(265);
        return TypeInferenceService.EqualityComplementDunder(dunderName) is { } complement
            && TypeInferenceService.CollectOperatorOverloads(symbol, complement).Count > 0;
    }

    private bool SupportsOperator(SemanticType type, string dunderName)
    {
        using var orderProbe269 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:270");
        orderProbe269.At(271);
        type = TypeChecker.OperandView(type);

        // String supports concatenation and comparison (check first, before BuiltinType)
        orderProbe269.At(274);
        if (type == SemanticType.Str)
        {
            return dunderName is DunderNames.Add or DunderNames.Mul or DunderNames.Eq or DunderNames.Ne or DunderNames.Lt or DunderNames.Le or DunderNames.Gt or DunderNames.Ge;
        }

        // Bytes supports concatenation, repetition, equality, comparison, and containment
        orderProbe269.At(280);
        if (type is UserDefinedType { Name: BuiltinNames.Bytes })
        {
            return dunderName is DunderNames.Add or DunderNames.Mul or DunderNames.Eq or DunderNames.Ne or DunderNames.Lt or DunderNames.Le or DunderNames.Gt or DunderNames.Ge or DunderNames.Contains;
        }

        // Builtin numeric types support arithmetic operations
        orderProbe269.At(286);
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
        orderProbe269.At(306);
        if (type is OptionalType)
        {
            return dunderName is DunderNames.Eq or DunderNames.Ne;
        }

        // Generic types — check TypeSymbol metadata (populated by discovery)
        orderProbe269.At(312);
        if (type is GenericType generic)
        {
            using var orderProbe312 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:313");
            orderProbe312.At(314);
            var typeSymbol = Context.Builtins.GetType(generic.Name);
            orderProbe312.At(315);
            if (typeSymbol != null)
            {
                return DeclaresOperator(typeSymbol, dunderName);
            }
            // Fallback for user-defined generic types with GenericDefinition
            orderProbe312.At(320);
            if (generic.GenericDefinition != null)
            {
                return DeclaresOperator(generic.GenericDefinition, dunderName);
            }
            orderProbe312.At(324);
            return false;
        }

        // User-defined types
        orderProbe269.At(328);
        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            using var orderProbe328 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:329");
            // Operator methods (own AND inherited, #1719) and the equality complement.
            orderProbe328.At(331);
            if (DeclaresOperator(udt.Symbol, dunderName))
                return true;

            // Check protocol methods
            orderProbe328.At(335);
            if (udt.Symbol.ProtocolMethods.ContainsKey(dunderName))
                return true;

            // Check regular methods
            orderProbe328.At(339);
            if (udt.Symbol.Methods.Any(m => m.Name == dunderName))
                return true;

            // Fall back to CLR operator discovery for discovered stdlib types
            // (e.g., Sharpy.Timedelta defines op_UnaryNegation which maps to __neg__).
            orderProbe328.At(344);
            if (udt.Symbol.ClrType != null && ClrTypeHasOperator(udt.Symbol.ClrType, dunderName))
                return true;
        }

        orderProbe269.At(348);
        return false;
    }

    private static bool ClrTypeHasOperator(Type clrType, string dunderName)
    {
        using var orderProbe351 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:352");
        orderProbe351.At(353);
        var clrMethodName = DunderToClrOperatorMethod(dunderName);
        orderProbe351.At(354);
        if (clrMethodName == null)
            return false;

        orderProbe351.At(357);
        var methods = clrType.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        orderProbe351.At(358);
        foreach (var method in methods)
        {
            if (method.Name == clrMethodName)
                return true;
        }
        orderProbe351.At(363);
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
        using var orderProbe400 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:401");
        orderProbe400.At(402);
        if (type is not UserDefinedType udt)
            return false;

        // Fast path: Symbol is already resolved with TypeKind
        orderProbe400.At(406);
        if (udt.Symbol is { TypeKind: TypeKind.Enum })
            return true;

        // Cross-module fallback: ModuleLoader creates UserDefinedType without Symbol
        // for field types in imported classes. Look up the type name in the SymbolTable.
        orderProbe400.At(411);
        if (udt.Symbol == null && udt.Name != null)
        {
            using var orderProbe411 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("OperatorValidator.cs:412");
            orderProbe411.At(413);
            var symbol = Context.SymbolTable.Lookup(udt.Name);
            orderProbe411.At(414);
            if (symbol is TypeSymbol { TypeKind: TypeKind.Enum })
                return true;
        }

        orderProbe400.At(418);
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
