using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: Expression checking dispatch and small utilities.
/// Sub-partials: Operators, Literals, Access
/// </summary>
internal partial class TypeChecker
{
    public SemanticType CheckExpression(Expression expr)
    {
        // Periodic cancellation check (every N expressions)
        CheckCancellation();

        // Check cache
        var cached = _semanticInfo.GetExpressionType(expr);
        if (cached != null)
            return cached;

        // Track error count and error recovery marks before checking — if errors are
        // emitted or sub-expressions are marked as error recovery during this expression's
        // check and the result is UnknownType, it's error recovery (expected Unknown).
        int errorsBefore = _diagnostics.ErrorCount;
        int recoveryBefore = _errorRecoveryMarkCount;

        SemanticType type = expr switch
        {
            IntegerLiteral il => ClassifyIntegerLiteral(il),
            FloatLiteral fl => ClassifyFloatLiteral(fl),
            StringLiteral sl => CheckStringLiteral(sl),
            BytesLiteralExpression bytesLit => CheckBytesLiteral(bytesLit),
            BooleanLiteral => SemanticType.Bool,
            NoneLiteral => SemanticType.Void,
            Identifier id => CheckIdentifier(id),
            BinaryOp binOp => CheckBinaryOp(binOp),
            UnaryOp unOp => CheckUnaryOp(unOp),
            ComparisonChain chain => CheckComparisonChain(chain),
            SuperExpression superExpr => CheckSuperExpression(superExpr),
            MemberAccess memberAccess => CheckMemberAccess(memberAccess),
            IndexAccess indexAccess => CheckIndexAccess(indexAccess),
            FunctionCall call => CheckFunctionCallAndEndItsStores(call),
            ListLiteral or SetLiteral => CheckListOrSetLiteral(expr),
            DictLiteral dict => CheckDictLiteral(dict),
            TupleLiteral tuple => CheckTupleLiteral(tuple),
            GeneratorExpression genExpr => CheckGeneratorExpression(genExpr),
            ListComprehension or SetComprehension => CheckListOrSetComprehension(expr),
            DictComprehension dictComp => CheckDictComprehension(dictComp),
            DictSpreadComprehension dictSpreadComp => CheckDictSpreadComprehension(dictSpreadComp),
            ConditionalExpression cond => CheckConditionalExpression(cond),
            LambdaExpression lambda => CheckLambda(lambda),
            TypeCoercion coercion => CheckTypeCoercion(coercion),
            TypeCheck typeCheck => CheckTypeCheck(typeCheck),
            MaybeExpression maybeExpr => CheckMaybeExpression(maybeExpr),
            TryExpression tryExpr => CheckTryExpression(tryExpr),
            QuestionMarkExpression qm => CheckQuestionMarkExpression(qm),
            Parenthesized paren => CheckExpression(paren.Expression),
            FStringLiteral fstr => CheckFStringLiteral(fstr),
            TStringLiteral tstr => CheckTStringLiteral(tstr),
            EllipsisLiteral => SemanticType.Void,
            SliceAccess sliceAccess => CheckSliceAccess(sliceAccess),
            MultiAxisAccess multiAxis => CheckMultiAxisAccess(multiAxis),
            WalrusExpression walrus => CheckWalrusExpression(walrus),
            AwaitExpression awaitExpr => CheckAwaitExpression(awaitExpr),
            SpreadElement spread => CheckExpression(spread.Value),
            StarExpression star => CheckExpression(star.Operand),
            ModifiedArgument modArg => CheckModifiedArgument(modArg),
            MatchExpression matchExpr => CheckMatchExpression(matchExpr),
            _ => HandleUnrecognizedExpression(expr)
        };

        // #1138: A GenericFunctionType (identity[int]) is an internal carrier used to pass explicit
        // type arguments from an IndexAccess to its enclosing FunctionCall — never a first-class value.
        // It is legal only as the immediate callee of a call (`identity[int](x)`); CheckFunctionCall
        // marks that node in _currentCallCallee. If one surfaces on any other node, the user tried to
        // use it as a value (assign / pass / store / return); error here so it never escapes to codegen,
        // where GenerateIndexAccess would emit `identity[int]` as C# element access (CS0021 → SPY0908).
        // Substitute UnknownType and fall through to the error-recovery block below so the new error +
        // Unknown result marks this node as error recovery, preserving downstream cascade suppression.
        if (type is GenericFunctionType genericFnRef && !IsCurrentCallCallee(expr))
        {
            AddError(
                $"a generic function reference must be called; '{genericFnRef.FunctionSymbol.Name}[...]' cannot be used as a value",
                expr, code: DiagnosticCodes.Semantic.GenericFunctionReferenceNotCalled);
            type = SemanticType.Unknown;
        }

        // #1192: the type-side counterpart. A generic TYPE reference (Box[int], difflib.Matcher[str],
        // Outer.Inner[int], tuple[int, str]) names a type: legal as the thing being constructed, as a
        // type argument, or in a type test — never as a value. Uncalled it reached codegen as C#
        // element access on a type name (CS0021/CS0119 behind SPY0908). The test is the RECORDED
        // GenericReference fact, never `type is GenericType`: every list and dict value has a
        // GenericType expression type and must stay untouched. NestedTypeRef is caught here too, even
        // though its expression typing stays on the value-indexing path, because the fact is recorded
        // either way; TupleTypeRef joins them because it is a type reference in every sense but its
        // spelling (#1200).
        if (expr is IndexAccess typeReferenceAccess
            && _semanticInfo.GetGenericReference(typeReferenceAccess) is
            {
                Kind: GenericReferenceKind.GenericTypeRef
                    or GenericReferenceKind.ModuleType
                    or GenericReferenceKind.NestedTypeRef
                    or GenericReferenceKind.TupleTypeRef
            } typeReference
            && !IsCurrentCallCallee(expr)
            && !IsCurrentMemberAccessQualifier(expr)
            && !_semanticInfo.IsTypeReference(expr)
            && !ReferenceEquals(UnwrapParenthesized(expr), _typeTestTypeArgument))
        {
            AddError(
                $"a generic type reference must be constructed; '{DescribeTypeReference(typeReference)}[...]' "
                + "cannot be used as a value",
                expr, code: DiagnosticCodes.Semantic.GenericTypeReferenceNotConstructed);
            type = SemanticType.Unknown;
        }

        // #1168, #1170: the value-position rules for callable references. A reference in callee
        // position is exempt throughout — for the same reason as the #1138 arm above, the call path
        // resolves the target against the arguments — and parentheses do not make a callee a value
        // (IsCurrentCallCallee compares through them).
        if (expr is Identifier or MemberAccess && !IsCurrentCallCallee(expr)
            && !IsCurrentMemberAccessQualifier(expr))
        {
            // #1593: a function reference in value position (f = deprecated_add) is the deprecation
            // surface — the call site (f(1, 2)) invokes a delegate with no Symbol. Fire SPY0466 here.
            if (expr is Identifier refId
                && _semanticInfo.GetIdentifierSymbol(refId) is FunctionSymbol refFunc)
            {
                CheckDeprecatedUsage(refFunc, expr);
            }

            type = CheckValuePositionReference(expr, type);
        }

        // Track error recovery: if the result is UnknownType and either new errors were
        // emitted or sub-expressions were marked as error recovery, mark this expression
        // as error recovery too. This enables transitive propagation — if MathUtil.square
        // returns Unknown because MathUtil (a TypeSymbol ref) was Unknown, the MemberAccess
        // also gets marked as error recovery.
        if (type is UnknownType &&
            (_diagnostics.ErrorCount > errorsBefore || _errorRecoveryMarkCount > recoveryBefore))
        {
            MarkExpressionAsErrorRecovery(expr,
                ErrorRecoveryReason.Propagated(
                    "a sub-expression reported an error or claimed recovery"));
        }

        // Cache the result
        _semanticInfo.SetExpressionType(expr, type);
        return type;
    }

    /// <summary>
    /// True when <paramref name="expr"/> is the immediate callee of the FunctionCall currently being
    /// checked (see <c>_currentCallCallee</c>). Both nodes are compared through <see cref="UnwrapParenthesized"/>
    /// because a parenthesized callee like <c>(identity[int])(5)</c> is legal and CheckExpression recurses
    /// through <see cref="Parenthesized"/> wrappers — the guard must accept both the wrapper and the inner
    /// node. Reference equality: AST records use identity comparison via SemanticInfo (#1138).
    /// </summary>
    private bool IsCurrentCallCallee(Expression expr)
    {
        if (_currentCallCallee == null)
            return false;
        return ReferenceEquals(UnwrapParenthesized(_currentCallCallee), UnwrapParenthesized(expr));
    }

    /// <summary>
    /// True when <paramref name="expr"/> is the expression of the ExpressionStatement currently being
    /// checked (#1942/#1617): a bare method-group statement (<c>"abc".upper</c>) is #1617's
    /// elide-and-warn no-op, not the R-AP value-position refusal. Compared through parentheses,
    /// like <see cref="IsCurrentCallCallee"/>.
    /// </summary>
    private bool IsCurrentStatementExpression(Expression expr)
    {
        if (_currentStatementExpression == null)
            return false;
        return ReferenceEquals(UnwrapParenthesized(_currentStatementExpression), UnwrapParenthesized(expr));
    }

    /// <summary>
    /// True when <paramref name="expr"/> is the qualifier of the MemberAccess currently being checked
    /// (see <c>_currentMemberAccessQualifier</c>). A generic type reference is legal there —
    /// <c>Box[int].of(42)</c> names the type a static member is reached through, rather than using it
    /// as a value (#1192). Compared through parentheses for the same reason
    /// <see cref="IsCurrentCallCallee"/> is.
    /// </summary>
    private bool IsCurrentMemberAccessQualifier(Expression expr)
    {
        if (_currentMemberAccessQualifier == null)
            return false;
        return ReferenceEquals(UnwrapParenthesized(_currentMemberAccessQualifier), UnwrapParenthesized(expr));
    }

    /// <summary>The type's name as written, for the #1192 uncalled-type-reference diagnostic.</summary>
    private static string DescribeTypeReference(GenericReference reference)
        => reference.TargetSymbol?.Name ?? "type";

    /// <summary>
    /// <c>CheckExpression</c>'s default arm (documented-by-design in DispatchSiteInventoryTests):
    /// deliberately LOUD, never a silent default — an expression kind with no arm is reported as
    /// an internal compiler error and typed <see cref="SemanticType.Unknown"/>, so no semantic
    /// decision keys on the default. Every concrete kind is expected to have its own arm.
    /// </summary>
    private SemanticType HandleUnrecognizedExpression(Expression expr)
    {
        AddError(
            $"Internal: unrecognized expression type '{expr.GetType().Name}'. This is a compiler bug — please report it.",
            expr, code: DiagnosticCodes.Semantic.UnrecognizedExpressionType);
        return SemanticType.Unknown;
    }

    private SemanticType ClassifyIntegerLiteral(IntegerLiteral il)
    {
        var result = Shared.IntegerLiteralClassifier.Classify(il.Value, il.Suffix);
        if (result.IsError)
        {
            AddError(result.ErrorMessage!,
                il, code: DiagnosticCodes.Semantic.NumericLiteralOutOfRange);
            return result.Type;
        }
        return result.Type;
    }

    /// <summary>
    /// A float literal is refused at its own type's range exactly as an integer literal is
    /// (SPY0210, #2340): <c>1e400</c> is not a silent infinity, and neither <c>1e39f</c> nor
    /// <c>1e29m</c> reaches code generation. The resolved type is returned either way, as
    /// <see cref="ClassifyIntegerLiteral"/> does.
    /// </summary>
    private SemanticType ClassifyFloatLiteral(FloatLiteral fl)
    {
        var result = Shared.FloatLiteralClassifier.Classify(fl.Value, fl.Suffix);
        if (result.IsError)
        {
            AddError(result.ErrorMessage!,
                fl, code: DiagnosticCodes.Semantic.NumericLiteralOutOfRange);
        }
        return result.Type;
    }

    private SemanticType CheckModifiedArgument(ModifiedArgument modArg)
    {
        // Handle inline out declarations: out value: int, out value: auto, out let value[: int], out var value[: int]
        if (modArg.InlineName != null)
        {
            // Resolve the inline type annotation via TypeResolver (TypeResolver returns UnknownType
            // for "auto", which maps to C# var). An unannotated `out let v` has no annotation at
            // all: its type flows from the callee through the same Unknown write-back as `auto`
            // (#1974, R-BM).
            var resolvedType = modArg.InlineType == null
                ? SemanticType.Unknown
                : _typeResolver.ResolveTypeAnnotation(modArg.InlineType, AnnotationPosition.Value);

            // Bind the name exactly as a walrus does (#1560 D1 §2, R3): an already-bound name is
            // REBOUND by a chained successor — the emitter then passes the existing C# local as
            // `out v` instead of declaring a second `out int v` (CS0128) — and a fresh name is
            // declared. The escape is part of the binding's identity (#1326).
            if (TryReportNonVariableRedefinition(modArg.InlineName, modArg.Argument.LineStart, modArg.Argument.ColumnStart, modArg.Span))
                return SemanticType.Unknown;

            // `out let v` and `out var v` introduce (#1974, R-BM): they have no predecessor and shadow
            // whatever holds the name, as a `let` statement does. `out v: T` / `out v: auto` rebind an
            // existing variable only where it is the calling function's own (N6 D8, the owner's O2
            // ruling): a name bound outside the function is no predecessor, so the declaration is a
            // fresh local, reaching no const, type or N6 check of the outer name.
            var candidate = modArg.Introducer != Introducer.None
                ? null
                : _symbolTable.Lookup(modArg.InlineName, searchParents: false)
                    ?? InlineOutSameFunctionBinding(modArg.InlineName);
            if (candidate is VariableSymbol { IsConstant: true })
            {
                AddError($"Cannot reassign constant variable '{modArg.InlineName}'",
                    modArg.Argument.LineStart, modArg.Argument.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidAssignmentTarget, span: modArg.Span);
                return SemanticType.Unknown;
            }

            // Of either spelling: `x` in backticks and x are one name to this question (R5).
            if (candidate is VariableSymbol held && IsLetBinding(held))
            {
                ReportStoreToLet(modArg.InlineName, modArg);
                return SemanticType.Unknown;
            }

            var predecessor = ExpressionRebindingPredecessor(candidate, modArg.IsNameBacktickEscaped);
            var bindingType = resolvedType;
            if (predecessor != null)
            {
                // `out v: auto` on a bound v re-uses the variable as it is; an explicit annotation
                // must fit the variable's type, as any rebinding must (#1301).
                var boundExisting = GetVariableType(predecessor);
                if (resolvedType is UnknownType)
                {
                    bindingType = boundExisting;
                }
                else if (boundExisting is not UnknownType && !IsAssignable(resolvedType, boundExisting))
                {
                    ReportValueTypeMismatch(
                        $"Cannot assign type '{resolvedType.GetDisplayName()}' to variable of type "
                        + $"'{boundExisting.GetDisplayName()}'",
                        modArg.Argument, boundExisting,
                        modArg.Argument.LineStart, modArg.Argument.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeMismatch, span: modArg.Span);
                    return SemanticType.Unknown;
                }
                else if (boundExisting is not UnknownType)
                {
                    bindingType = boundExisting;
                }
            }

            var newSymbol = NewVariable(modArg.InlineName, modArg.IsNameBacktickEscaped, bindingType,
                modArg.Argument.LineStart, modArg.Argument.ColumnStart, modArg.Span,
                nameLine: modArg.Argument.LineStart, nameColumn: modArg.Argument.ColumnStart,
                isLet: modArg.Introducer == Introducer.Let);
            _symbolTable.DefineInBlock(newSymbol);
            RecordExpressionBinding(modArg, newSymbol, predecessor, bindingType);
            _semanticInfo.SetInlineOutSymbol(modArg, newSymbol);

            // Record type for the Argument (Identifier) sub-expression so codegen can find it
            _semanticInfo.SetExpressionType(modArg.Argument, bindingType);

            // For 'auto', TypeResolver returns UnknownType here — the callee is not resolved yet
            // (argument checking runs BEFORE overload resolution), so there is nothing to infer
            // FROM at this point. No DeliberatelyPermissive mark is placed: WriteBackAutoOutBindingType
            // (called once the callee resolves, from ValidateCallArguments/ValidateKeywordArguments
            // for a Sharpy callee and CheckClrBindingArguments for a CLR one) overwrites bindingType
            // with the resolved out/ref parameter's type, and RefuseUnresolvedAutoOutBindings — run
            // once the whole enclosing call has been checked — reports a NAMED refusal (SPY0203) if
            // nothing ever did (#1675). Either way this Unknown is accounted for by the time the
            // module finishes checking, never by a standing DP permit.

            // Return the binding's type; CheckExpression caches it on the ModifiedArgument node
            return bindingType;
        }

        var keyword = modArg.Modifier.ToString().ToLowerInvariant();
        if (modArg.Modifier is Parser.Ast.ParameterModifier.Ref or Parser.Ast.ParameterModifier.Out)
        {
            if (modArg.Argument is not (Identifier or MemberAccess or IndexAccess))
            {
                AddError($"'{keyword}' argument must be a variable",
                    modArg.Argument, code: DiagnosticCodes.Semantic.ModifierRequiresVariable);
                return CheckExpression(modArg.Argument);
            }
        }

        var operandType = CheckExpression(modArg.Argument);

        // plan-775c50 D7: a name-shaped operand is refused by what it RESOLVES to, never by its
        // spelling — a bare, qualified or aliased spelling of one value gets one verdict. A property
        // has no storage to pass by reference, under any modifier, in every host, with a default or
        // not (Q8). A const is no variable the callee may write, under `ref` / `out`. `in` on a const
        // is not refused here: a computed const runs, and a literal const is the owner's open cell
        // (SPY0908 CS8156 today, left exactly as it is).
        var refusedKind = (ResolveModifiedOperandKind(modArg.Argument), modArg.Modifier) switch
        {
            (ModifiedOperandKind.Property, _) => "a property",
            (ModifiedOperandKind.Const, Parser.Ast.ParameterModifier.Ref or Parser.Ast.ParameterModifier.Out) => "a const",
            _ => null,
        };
        if (refusedKind != null)
        {
            AddError(
                $"'{keyword}' argument must be a variable; '{DescribeOperand(modArg.Argument)}' is {refusedKind}",
                modArg.Argument, code: DiagnosticCodes.Semantic.ModifierRequiresVariable);
        }
        else if (modArg.Modifier is Parser.Ast.ParameterModifier.Ref or Parser.Ast.ParameterModifier.Out
            && modArg.Argument is Identifier storedId)
        {
            // N6 (plan-074752 D3, Q2): the callee writes an `out x` / `ref x` operand, so it is a store and
            // asks the one bare-store seam: an undeclared operand of another function or the module is
            // SPY0621; a declared one writes the declared binding the read above bound. A refused
            // operand is error recovery: a definition's type (SPY0622) never meets the parameter's.
            if (TryRefuseArgumentStore(modArg, storedId))
                return SemanticType.Unknown;
        }
        return operandType;
    }

    /// <summary>What a <c>ref</c> / <c>out</c> / <c>in</c> operand resolves to (plan-775c50 D7).</summary>
    private enum ModifiedOperandKind
    {
        /// <summary>Anything the rule admits: a variable, a field, an element, or an unresolved name.</summary>
        Other,
        Property,
        Const,
    }

    /// <summary>
    /// Classifies a modified operand by the symbol the checker bound it to: the identifier's bound
    /// symbol, a module-qualified member's resolved export, a type-qualified member's resolved field,
    /// or the member the receiver's resolved type declares (a type-denoting receiver of any spelling
    /// through <see cref="DenotedTypeSymbolOf"/>, an instance receiver through its type). Called after
    /// the operand is checked, so every record it reads is in place.
    /// </summary>
    private ModifiedOperandKind ResolveModifiedOperandKind(Expression operand)
    {
        static ModifiedOperandKind OfSymbol(Symbol? symbol) => symbol switch
        {
            VariableSymbol { IsModuleProperty: true } => ModifiedOperandKind.Property,
            VariableSymbol { IsConstant: true } => ModifiedOperandKind.Const,
            _ => ModifiedOperandKind.Other,
        };

        switch (operand)
        {
            case Identifier id:
                // A rebinding is the binding it rebinds (plan-4f7aad D2): after a declared store (`global x`,
                // `x = 3`) the read binds the store's chain member, whose root is the declared binding — a
                // module property there, which no `out` / `ref` / `in` operand may be.
                return OfSymbol(RootOf(_semanticInfo.GetIdentifierSymbol(id)));
            case MemberAccess { Member.Length: > 0 } access:
                if (_semanticInfo.GetModuleMemberResolution(access) is { } moduleMember)
                    return OfSymbol(moduleMember.Member);
                if (_semanticInfo.GetMemberAccessResolution(access) is { } typeMember)
                    return OfSymbol(typeMember.Member);

                var receiverType = _semanticInfo.GetExpressionType(access.Object) ?? SemanticType.Unknown;
                var owner = DenotedTypeSymbolOf(access.Object, receiverType) is var (denoted, _)
                    ? denoted
                    : (access.IsNullConditional ? UnwrapOneNullableLayer(receiverType) : receiverType) switch
                    {
                        UserDefinedType udt => udt.Symbol ?? _symbolTable.LookupType(udt.Name),
                        GenericType generic => GenericDefinitionOf(generic),
                        _ => null,
                    };
                if (owner == null)
                    return ModifiedOperandKind.Other;
                if (FindFieldInHierarchy(owner, access.Member).Field is { } field)
                    return OfSymbol(field);
                return FindPropertyInHierarchy(owner, access.Member).Property != null
                    ? ModifiedOperandKind.Property
                    : ModifiedOperandKind.Other;
            default:
                return ModifiedOperandKind.Other;
        }
    }

    /// <summary>The operand's source spelling for a diagnostic: a name or a dotted member chain.</summary>
    private static string DescribeOperand(Expression operand) => operand switch
    {
        Identifier id => id.Name,
        MemberAccess { Object: Identifier or MemberAccess } access => $"{DescribeOperand(access.Object)}.{access.Member}",
        MemberAccess access => access.Member,
        _ => "the operand",
    };

    /// <summary>
    /// #1675: once a call's callee has resolved to a concrete signature, writes that signature's
    /// parameter type onto an inline <c>out x: auto</c> binding at <paramref name="argNode"/> —
    /// replacing the <see cref="UnknownType"/> <see cref="CheckModifiedArgument"/> left as a
    /// placeholder before the callee was known. A no-op for every other argument shape (a plain
    /// argument, an explicit <c>out x: int</c>, or an auto binding already typed by rebinding an
    /// existing variable — <see cref="CheckModifiedArgument"/> already gave those a real type), so
    /// every call site of this method can pass EVERY positional/keyword argument node unconditionally
    /// rather than pre-filtering for <see cref="ModifiedArgument"/>. Called from the two seams that
    /// resolve a callee to a concrete parameter type: <see cref="ValidateCallArguments"/>/
    /// <see cref="ValidateKeywordArguments"/> for a Sharpy-declared callee (mirrors the resolved
    /// <see cref="ParameterSymbol.Type"/>) and <see cref="CheckClrBindingArguments"/> for a CLR one
    /// (mirrors the bridged, by-ref-stripped CLR parameter type — "bridged... exactly as the
    /// argument seam bridges it" per plan-d35e69 Design Decision 7).
    /// </summary>
    private void WriteBackAutoOutBindingType(Expression? argNode, SemanticType resolvedParamType)
    {
        if (argNode is not ModifiedArgument { InlineName: not null } modArg
            || resolvedParamType is UnknownType)
        {
            return;
        }

        var symbol = _semanticInfo.GetInlineOutSymbol(modArg);
        if (symbol == null || symbol.Type is not UnknownType)
        {
            return; // Not an auto binding, or already typed (explicit annotation or rebinding).
        }

        // Both channels (plan-775c50 D6): CheckModifiedArgument recorded the Unknown placeholder in
        // the binding too (RecordExpressionBinding), and MaterializeVariableTypes copies the binding
        // onto symbol.Type at the freeze point, so writing symbol.Type alone was undone there and
        // every reader after analysis (the emitter's predeclared `out` local) saw Unknown.
        SemanticBinding.SetVariableType(symbol, resolvedParamType);
        symbol.Type = resolvedParamType;
        _semanticInfo.SetExpressionType(modArg, resolvedParamType);
        _semanticInfo.SetExpressionType(modArg.Argument, resolvedParamType);
    }

    /// <summary>
    /// #1675: an inline <c>out x: auto</c> argument whose bound symbol is STILL <see cref="UnknownType"/>
    /// once the whole enclosing call has been checked means no route ever matched it against a
    /// resolved out/ref parameter — the callee never resolved at all, or it resolved to something
    /// with no out/ref parameter at that position. Either way the type genuinely cannot be inferred,
    /// so it is refused BY NAME rather than left <c>Unknown</c> under a standing permissive mark
    /// nothing downstream ever resolves. Called once per <see cref="FunctionCall"/> from
    /// <see cref="CheckFunctionCall"/>, after every resolution route has had its chance to write the
    /// real type back via <see cref="WriteBackAutoOutBindingType"/>.
    /// </summary>
    private void RefuseUnresolvedAutoOutBindings(FunctionCall call)
    {
        foreach (var arg in call.Arguments)
            RefuseUnresolvedAutoOutBinding(arg);
        foreach (var kwarg in call.KeywordArguments)
            RefuseUnresolvedAutoOutBinding(kwarg.Value);
    }

    /// <summary>Refuses one argument of <see cref="RefuseUnresolvedAutoOutBindings"/>; a no-op for any other shape.</summary>
    private void RefuseUnresolvedAutoOutBinding(Expression argument)
    {
        if (argument is not ModifiedArgument { InlineName: not null } modArg
            || _semanticInfo.GetInlineOutSymbol(modArg) is not { Type: UnknownType })
        {
            return;
        }

        AddError(
            (modArg.Introducer != Introducer.None
                ? $"Cannot infer the type of 'out {modArg.Introducer.Prefix()}{modArg.InlineName}'"
                : $"Cannot infer the type of 'auto' for '{modArg.InlineName}'")
            + ": the callee has no resolved signature",
            modArg.Argument.LineStart, modArg.Argument.ColumnStart,
            code: DiagnosticCodes.Semantic.UndefinedMember, span: modArg.Span);
        MarkExpressionAsErrorRecovery(modArg.Argument,
            ErrorRecoveryReason.AlreadyReported("'auto' could not be inferred — reported just above (#1675)"));
    }

    private SemanticType CheckAwaitExpression(AwaitExpression awaitExpr)
    {
        if (!_currentFunctionIsAsync)
        {
            AddError("'await' can only be used inside 'async def' functions",
                awaitExpr, code: DiagnosticCodes.Semantic.AwaitOutsideAsync);
            return SemanticType.Unknown;
        }

        var operandType = CheckExpression(awaitExpr.Operand);

        if (operandType is TaskType taskType)
            return taskType.ResultType ?? SemanticType.Void;

        if (operandType is UnknownType)
            return SemanticType.Unknown;

        AddError($"Cannot await non-Task type '{operandType.GetDisplayName()}'",
            awaitExpr, code: DiagnosticCodes.Semantic.InvalidAwaitOperand);
        return SemanticType.Unknown;
    }

    private SemanticType CheckIdentifier(Identifier id)
    {
        // Special validation for 'self' - must be used inside an instance method
        if (id.Name == "self")
        {
            if (_currentClass == null)
            {
                AddError("'self' can only be used inside instance methods",
                    id, code: DiagnosticCodes.Semantic.InvalidSelfUsage);
                return SemanticType.Unknown;
            }
            // Normal identifier lookup will follow and find the self parameter
        }

        // 'Nothing' was removed — users should use None() for Optional construction
        if (id.Name == "Nothing")
        {
            AddError("'Nothing' is not a valid identifier. Use 'None()' to construct an empty Optional, or 'None' for the null literal",
                id, code: DiagnosticCodes.Semantic.InvalidNothingUsage);
            return SemanticType.Unknown;
        }

        // A name a `from M import *` bound over a builtin is ambiguous WHERE IT IS USED, not at the
        // import — C#'s CS0104 rule (#1324). Reporting at the import would refuse
        // `from numpy import *` in a file that never touches `sum`, which is both louder and less
        // precise than the language Sharpy is bound to by Axiom 1. A backtick-escaped reference is
        // the user naming their own symbol and is never ambiguous.
        if (!id.IsNameBacktickEscaped
            && _symbolTable.AmbiguousGlobImports.TryGetValue(id.Name, out var globModule))
        {
            AddError(
                $"'{id.Name}' is an ambiguous reference between '{globModule}.{id.Name}' (bound by "
                + $"'from {globModule} import *') and the builtin '{id.Name}'. Qualify it as "
                + $"'{globModule}.{id.Name}', or reach the builtin as 'builtins.{id.Name}' (which "
                + "needs 'import builtins' — the module is not implicitly in scope), or import it "
                + $"explicitly with 'from {globModule} import {id.Name}' to state which one you mean",
                id, code: DiagnosticCodes.Validation.AmbiguousGlobImportOfBuiltin);
            return SemanticType.Unknown;
        }

        var (symbol, escapeDeclaredShadow) = LookupBySpelling(id);

        // A bare name of an enclosing type's member, bound or not: one verdict per read POSITION
        // (P21h D8, R-JJ; TypeChecker.ClassScopeRule) — in a method body the class-scope rule's
        // crossing steer (#1786, R-Y); in an initializer, a property default, a const initializer or
        // a parameter default exactly the siblings C# resolves there, and one SPY0200 naming the
        // position for the rest. Before the bound path types the class body's own VariableSymbol
        // (which has no C# local behind it — SPY0909 at emission).
        if (!escapeDeclaredShadow && TryResolveClassBodySiblingRead(id, symbol) is { } siblingReadType)
            return siblingReadType;

        if (symbol == null && DeclarationGoverning(id.Name) is { Refused: true })
        {
            // N6 (plan-074752 D2): the name's declaration was refused for naming no binding; that refusal
            // is the one diagnostic, so a read under it is not "undefined" a second time, and no consumer
            // that reads this identifier reports a consequence of it (plan-4f7aad T9: RefusedN6Reads).
            _refusedN6Reads.Add(id);
            MarkExpressionAsErrorRecovery(id,
                ErrorRecoveryReason.AlreadyReported("its 'global' / 'nonlocal' declaration was refused (SPY0623)"));
            return SemanticType.Unknown;
        }

        if (symbol == null)
        {
            // Don't error on tagged union constructors — they're handled by CheckFunctionCall
            if (_symbolTable.BuiltinRegistry.IsTaggedUnionConstructor(id.Name))
            {
                // These are function-call constructors, not bare identifiers.
                // If we get here, it means the user wrote e.g. 'x = Some' without calling it.
                AddError($"'{id.Name}' must be called as a function, e.g. '{id.Name}(value)'",
                    id, code: DiagnosticCodes.Semantic.NotCallable);
                return SemanticType.Unknown;
            }

            // Check if this identifier is a root cause (e.g., from a failed import).
            // If so, suppress the error - the root cause was already reported.
            // Mark as error recovery so the Unknown type doesn't trigger SPY0907.
            if (_diagnostics.IsRootCause(id.Name))
            {
                MarkExpressionAsErrorRecovery(id,
                    ErrorRecoveryReason.AlreadyReported(
                        "the import that would define this name failed (SPY0300)"));
                return SemanticType.Unknown;
            }

            // Inline CLR namespace resolution: a backtick-escaped identifier (e.g., `System`)
            // that hasn't been imported can resolve directly to a .NET namespace.
            if (id.IsNameBacktickEscaped && ModuleRegistry != null)
            {
                var resolved = TryResolveInlineClrNamespace(id);
                if (resolved != null)
                    return resolved;
            }

            // Only the unescaped spelling is the placeholder; an unbound `_` (escaped) is an
            // ordinary undefined name (#2166).
            if (id.Name == "_" && !id.IsNameBacktickEscaped)
            {
                AddError("'_' placeholder can only be used inside function call arguments for partial application (e.g., f(_, 2)). "
                    + "If you intended a throwaway variable, assign it first: _ = ...",
                    id, code: DiagnosticCodes.Parser.PlaceholderOutsideCallOrOperator);
                return SemanticType.Unknown;
            }

            // The name exists — escape-declared — and the bare spelling found no builtin to fall
            // back to (#1328). Say that, instead of an edit-distance guess: the declaration is
            // usually a few lines up, and the only thing wrong is the missing escape.
            if (escapeDeclaredShadow)
            {
                AddError(
                    $"'{id.Name}' is declared with a backtick escape (`{id.Name}`), which makes the "
                    + $"escaped spelling its name. Write `{id.Name}` to refer to it — a bare "
                    + $"'{id.Name}' denotes the builtin namespace the escape steps out of, and no "
                    + "builtin has that name.",
                    id, code: DiagnosticCodes.Semantic.UndefinedVariable);
                return SemanticType.Unknown;
            }

            var message = $"Undefined identifier '{id.Name}'";
            string? suggestedName = null;

            // Enhanced diagnostic for Python developers: if the identifier was
            // declared inside a now-exited block scope (for/if/while/try/with/
            // except/match/comprehension), explain why it isn't visible here.
            // Sharpy uses block scoping (unlike Python, where for-loop and
            // except variables leak into the enclosing function).
            if (_symbolTable.TryGetExitedVariable(id.Name, out var blockType, out var declLine))
            {
                if (blockType == "comprehension")
                {
                    message += $". Note: '{id.Name}' was declared inside a comprehension"
                        + " — in Sharpy, comprehension variables (including walrus assignments)"
                        + " don't leak to outer scope (unlike Python 3.8+)";
                }
                else if (blockType == SymbolTable.HeaderScope)
                {
                    message += $". Note: '{id.Name}' was declared in a header at line {declLine}"
                        + " — a name that 'let' or 'var' introduces there lives in that construct only";
                }
                else
                {
                    message += $". Note: '{id.Name}' was declared inside a {blockType} block"
                        + $" at line {declLine} — in Sharpy, block-scoped variables are"
                        + " not accessible outside their block (unlike Python)";
                }
            }
            else
            {
                suggestedName = FindSuggestion(id.Name);
                message += Utilities.EditDistance.DidYouMean(suggestedName);
            }

            AddError(message, id, code: DiagnosticCodes.Semantic.UndefinedVariable,
                data: SuggestionData(suggestedName));
            return SemanticType.Unknown;
        }

        // N2 at module level (plan-777361 D6, R-LJ): a read evaluated at load of a builtin its module declares at or
        // after the reader. Python's top-to-bottom reading finds the builtin, and scope finds the declaration.
        if (TryRefuseLoadTimeReadOfRedeclaredBuiltin(id, symbol))
            return SemanticType.Unknown;

        // A read past a function's own block-scoped variable of a module variable declared below the function: SPY0200,
        // interim until N5 rules it (#2425; P78 review F2).
        if (TryRefuseReadPastBlockOfLaterModuleVariable(id, symbol))
            return SemanticType.Unknown;

        // #1786 (R-Y): the name bound, but the walk passed a class/struct body that declares the
        // same name. The binding is right — Python resolves the module variable too — and the
        // EMISSION is not: a bare name in a C# method body binds the field. Record the crossing so
        // the emitter qualifies the access (Rule 2 node-keyed fact; see SemanticInfo.MergeFrom).
        RecordModuleAccessCrossingClassMember(id.Name, id);

        // Check if this is an error recovery symbol — a name whose DECLARATION was already refused,
        // so a reference to it must not cascade. Two shapes reach here: a failed import (SPY0300)
        // and a refused variadic property/event accessor parameter (SPY0496, #1462), both of which
        // bind the symbol as Unknown with IsErrorRecovery set. The diagnostic that refused it was
        // already reported, so the reference is legibly error recovery rather than an unexplained
        // Unknown.
        if (symbol.IsErrorRecovery)
        {
            _semanticInfo.SetIdentifierSymbol(id, symbol);
            MarkExpressionAsErrorRecovery(id,
                ErrorRecoveryReason.AlreadyReported(
                    "the symbol's declaration was already refused (a failed import, or a variadic "
                    + "accessor parameter refused by SPY0496)"));
            return SemanticType.Unknown;
        }

        _semanticInfo.SetIdentifierSymbol(id, symbol);

        // Check if this identifier has a narrowed type. Expression-level narrowings (the `and`
        // right-hand side, match arms) live in _narrowingContext and take precedence; statement-level
        // control-flow narrowings come from the CFG dataflow facts resolved against the variable's
        // live type (#1042). Each narrowing that implies an accessor also records a
        // NarrowedReadLowering so codegen applies it without re-deriving flow (#1081). Type-test
        // operands (`x is (not) None`, isinstance subjects) are exempt — they read the raw value.
        // R-TA (plan-4f7aad D3): a binding some function declares `global` / `nonlocal` is never narrowed — the facts and
        // the context entries are symbolic, keyed by spelling, and the binding the read resolved decides (NarrowsBinding).
        var rootBinding = symbol is VariableSymbol variable ? _semanticInfo.GetRootBinding(variable) : null;
        bool narrows = NarrowsRoot(rootBinding);
        if (!ReferenceEquals(id, _typeTestOperand) && narrows)
        {
            if (_narrowingContext.TryGetNarrowing(id.Name, source => SharesItsBindings(id, source), out var contextNarrowed, out var contextLowering))
            {
                // Persist the narrowed type for code generation and tooling (ISemanticQuery).
                _semanticInfo.SetNarrowedType(id, contextNarrowed!);
                if (contextLowering != null)
                    RecordNarrowedReadLowering(id, contextLowering);
                return contextNarrowed!;
            }

            if (symbol is VariableSymbol narrowableVar
                && ResolveNarrowedTypeFromFacts(id.Name, id, GetVariableType(narrowableVar)) is { } factRead)
            {
                _semanticInfo.SetNarrowedType(id, factRead.Type);
                RecordNarrowedReadLowering(id, factRead.Lowering);
                return factRead.Type;
            }
        }

        // R-T read-side: a rebinding version whose type is the payload of a wrapper
        // root binding needs the accessor to read through the C# slot (#1768).
        // R-TA (plan-4f7aad D3, W2): a store narrows too — its rebinding version is typed by the stored value, the
        // payload of a wrapper root. Under a declaration a call may store through it before this read, so a declared
        // binding's read keeps the declared type: the root's (the switch below), with no accessor.
        if (symbol is VariableSymbol rebindVar && !ReferenceEquals(id, _typeTestOperand) && narrows)
        {
            if (rootBinding is not null && !ReferenceEquals(rootBinding, rebindVar))
            {
                var rootType = GetVariableType(rootBinding);
                var versionType = GetVariableType(rebindVar);
                var lowering = LoweringForRemoveNone(rootType);
                if (lowering != null && versionType == lowering.Value.Type)
                {
                    RecordNarrowedReadLowering(id, lowering.Value.Lowering);
                }
            }
        }

        var identifierType = symbol switch
        {
            VariableSymbol varSymbol => GetVariableType(narrows ? varSymbol : rootBinding!),
            FunctionSymbol funcSymbol => FunctionType.FromParameters(funcSymbol.Parameters, funcSymbol.ReturnType),
            ModuleSymbol moduleSymbol => new ModuleType { Symbol = moduleSymbol },
            // Type aliases are transparent in every position (#1527): resolve the alias
            // to its target and type the identifier as if it were the target's own spelling.
            TypeAliasSymbol aliasSymbol => AliasTargetAsValue(aliasSymbol, exported: false),
            // Primitive type names (int, str, bool, float, etc.) used as function references
            // (e.g., map(int, items)) get a synthesized FunctionType so downstream consumers
            // like BuiltinReturnTypeInference can extract the return type.
            // bytes joins this gate only outside member-access qualifier position, because
            // bytes.fromhex needs the type-reference path (#1583, #1347).
            // Non-primitive TypeSymbols remain Unknown — resolved at FunctionCall level.
            TypeSymbol ts when PrimitiveConversionResolver.IsPrimitiveConversion(ts, _symbolTable.BuiltinRegistry) =>
                SynthesizePrimitiveFunctionType(ts),
            TypeSymbol ts when ts.Name == Shared.BuiltinNames.Bytes
                && !IsCurrentMemberAccessQualifier(id) =>
                SynthesizePrimitiveFunctionType(ts),
            // #1676: a non-primitive TypeSymbol read as a value now names its own carrier type — the
            // same UserDefinedType/GenericType shape a module-qualified reference already gets
            // (ModuleLoader's export-type switch, #1674) — instead of Unknown. Nothing downstream
            // depends on this being Unknown: CheckValuePositionReference (the #1168/#1170 choke point
            // in CheckExpression, run right after this for every position that is not the current
            // call's own callee) re-derives the constructor-reference classification from the SYMBOL
            // independently (ClassifyConstructorReference's spelling-lookup arm), never from this
            // cached type. The one position CheckValuePositionReference does NOT reach — the callee
            // of a direct construction (`Point(3)`, exempt via IsCurrentCallCallee) — needs a real,
            // non-Unknown type of its own: construction there is decided by CheckConstructorCall from
            // the SYMBOL, never from this cached type, so SelfConstructionOf's self-reference is exactly
            // as inert for it as Unknown was, minus the standing DeliberatelyPermissive mark.
            //
            // EXCLUDED at the member-access qualifier position (`Outer.Inner[int]`'s `Outer`), joining
            // the same `!IsCurrentMemberAccessQualifier` gate the bytes arm above uses, for a
            // DIFFERENT reason found by measurement: GenericReferenceResolver's nested-generic-type arm
            // (`Outer.Inner[int](6)`, #1211) is gated on `ownerType is UnknownType` to tell "the
            // qualifier names a TYPE" apart from "the qualifier names an INSTANCE receiver with a
            // generic method" — its own comment states the qualifier "produced the intentional Unknown
            // that a non-primitive TypeSymbol reference gets". Losing that Unknown here made `Outer`
            // read as an instance receiver, and `TypeQualifierProvesMemberAbsent`
            // /`ClrReflectionProvesMemberAbsent` then reported the false "Type 'Outer' has no member
            // 'Inner'" — caught by the constructor_reference_tripwire fixture during verification, not
            // anticipated by plan-d35e69's Design Decision 8. The qualifier keeps its Unknown (and, for
            // now, the one remaining DP mark below) until that resolver reads a SYMBOL-based signal
            // instead of the cached type.
            TypeSymbol ts when !IsCurrentMemberAccessQualifier(id) => SelfConstructionOf(ts),
            TypeSymbol => SemanticType.Unknown,
            // A bare generic type parameter used as a value (`T()` inside a generic function/class)
            // names its own type-parameter type — the same carrier a TYPE ANNOTATION spelling `T`
            // already resolves to (TypeResolver), so a value read and a type read of the same name
            // agree.
            TypeParameterSymbol tps => new TypeParameterType { Name = tps.Name },
            // `Symbol` is an unsealed abstract record (six concrete subtypes today), so the compiler
            // cannot itself prove the arms above are exhaustive (CS8509) — reaching this arm means a
            // SEVENTH subtype was added without a matching arm here, which is a compiler bug.
            _ => throw new InvalidOperationException(
                $"Identifier '{id.Name}' resolved to an unrecognized Symbol subtype "
                + $"'{symbol.GetType().Name}' — add a named arm above (#1676).")
        };

        // The one residual DP site (#1676): a non-primitive TypeSymbol read as a member-access
        // QUALIFIER stays Unknown (see the TypeSymbol arms above) because
        // GenericReferenceResolver's nested-generic-type arm reads that Unknown as its own "this
        // qualifier names a type" signal. Every other non-primitive TypeSymbol/TypeParameterSymbol
        // read now has a real carrier type from the switch above, so this can only fire for the
        // qualifier case.
        if (identifierType is UnknownType && symbol is not null)
        {
            MarkExpressionAsErrorRecovery(id,
                ErrorRecoveryReason.DeliberatelyPermissive(
                    "a type-name member-access qualifier is resolved at the member-access site, not here"));
        }

        // #1766: a LiteralString-typed identifier read is literal-derived, so
        // `x + "b"` stays admissible into a LiteralString slot (#1731).
        if (identifierType is LiteralStringType)
            _semanticInfo.SetLiteralDerived(id);

        return identifierType;
    }

    /// <summary>
    /// The type an alias read as a value has: its target's own (#1527, #1676), a conversion function when it names a
    /// primitive. An <paramref name="exported"/> alias (<c>lib.A</c>) asks the registry for the name WRITTEN in the alias,
    /// not for the resolved type's, and is Unknown when it names neither a builtin nor a user type.
    /// </summary>
    private SemanticType AliasTargetAsValue(TypeAliasSymbol aliasSymbol, bool exported)
    {
        var target = _typeResolver.ResolveAliasTarget(aliasSymbol, AnnotationPosition.Value);
        if (target is BuiltinType builtin)
        {
            var name = exported ? aliasSymbol.TypeAnnotation!.Name : builtin.Name;
            var registryType = _symbolTable.BuiltinRegistry.GetType(name);
            return ConversionFunction(registryType) ?? new UserDefinedType { Name = name, Symbol = registryType };
        }

        if (target is UserDefinedType userType)
            return ConversionFunction(userType.Symbol) ?? userType;
        return exported ? SemanticType.Unknown : target;

        SemanticType? ConversionFunction(TypeSymbol? type)
            => type != null && PrimitiveConversionResolver.IsPrimitiveConversion(type, _symbolTable.BuiltinRegistry)
                ? SynthesizePrimitiveFunctionType(type)
                : null;
    }

    /// <summary>
    /// Synthesizes a FunctionType for a primitive type name (int, str, bool, float, etc.)
    /// used as a function reference (e.g., map(int, items), filter(bool, items)).
    /// The return type is the primitive type itself. The input parameter uses a synthetic
    /// TypeParameterType so that generic type inference (e.g., filter[T]) does not
    /// over-constrain T from the predicate's parameter — only the iterable argument
    /// should bind T.
    /// </summary>
    private SemanticType SynthesizePrimitiveFunctionType(TypeSymbol ts)
    {
        var overloads = PrimitiveConversionResolver.ResolveOverloads(ts, _symbolTable.BuiltinRegistry)
            ?? _symbolTable.BuiltinRegistry.GetFunctionOverloads(ts.Name);
        if (overloads == null || overloads.Count == 0)
            return SemanticType.Unknown;

        // Pick the first single-parameter overload for arity reference
        var overload = overloads.FirstOrDefault(o => o.Parameters.Count == 1) ?? overloads[0];

        // Use a synthetic TypeParameterType for each input parameter so generic inference
        // treats the parameter as unconstrained (see GenericTypeInferenceService.IsSyntheticTypeParameter).
        var paramTypes = overload.Parameters
            .Select((_, i) => (SemanticType)new TypeParameterType
            {
                Name = GenericTypeInferenceService.SyntheticTypeParameterPrefix + i,
                DeclaringType = null
            })
            .ToList();

        return new FunctionType
        {
            ParameterTypes = paramTypes,
            ReturnType = overload.ReturnType
        };
    }

    /// <summary>The scope a parameter's default is being checked in, which takes no name of the default's (Q3).</summary>
    private Scope? _defaultValueScope;

    /// <summary>
    /// Whether a keyword walrus here has a construct or a block its name can live in (R-UC). The value of a module
    /// variable, of a member of a type body and of a default is neither; a lambda, a comprehension or a <c>match</c> in
    /// one is.
    /// </summary>
    private bool KeywordWalrusHasAHome
        => _symbolTable.CurrentScope.ShadowsItsOwnNames
            && !ReferenceEquals(_symbolTable.CurrentScope, _defaultValueScope);

    private SemanticType CheckWalrusExpression(WalrusExpression walrus)
    {
        var introduces = walrus.Introducer != Introducer.None;
        var homeless = introduces && !KeywordWalrusHasAHome;
        if (homeless)
        {
            AddError(
                $"'({walrus.Introducer.Prefix()}{walrus.Target} := ...)' has no block or construct to live in: a module-level "
                + "value, a class-body value and a default take no keyword walrus",
                walrus, code: DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition);
        }
        else if (TryReportNonVariableRedefinition(walrus.Target, walrus.LineStart, walrus.ColumnStart, walrus.Span))
        {
            return SemanticType.Unknown;
        }

        // Python class-scope rule (#1786, R-Y): ':=' is a store, so a bare walrus onto a name the
        // enclosing class body declares is refused like every other store form. Without this it
        // declared a fresh local and the program compiled, writing nothing the reader meant.
        if (!introduces && TryRefuseBareStore(walrus.Target, walrus, BareStoreForm.Walrus, walrus))
            return SemanticType.Unknown;

        RecordModuleAccessCrossingClassMember(walrus.Target, walrus);

        // N6 (plan-074752 D2, plan-4f7aad D2): a declared name's candidate is the binding its declaration
        // names, read from the declaration (StoreValidationBinding), never a nearer binding of the spelling.
        // A keyword walrus stores to no binding: it makes one.
        var candidate = introduces ? null : StoreValidationBinding(walrus.Target);
        if (candidate is VariableSymbol { IsConstant: true })
        {
            ReportStoreToConstant(walrus.Target, introduces: false, walrus);
            return SemanticType.Unknown;
        }

        var predecessor = ExpressionRebindingPredecessor(candidate, walrus.IsNameBacktickEscaped);

        SemanticType valueType;
        SemanticType? freshSlot = null;
        StorePosition freshPosition = StorePosition.Walrus;
        if (predecessor != null)
        {
            var boundExisting = DeclaredBindingType(predecessor);
            using (EnterStore(StorePosition.Walrus, boundExisting, walrus.Value))
                valueType = CheckExpression(walrus.Value);
        }
        else
        {
            // R-AE: a fresh walrus directly under a store slot takes the slot's type
            if (_storeContext is { Slot: not null and not UnknownType } sc && sc.IsDirectOperand(walrus))
            {
                freshSlot = sc.Slot;
                freshPosition = sc.Position;
                using (EnterStore(freshPosition, freshSlot, walrus.Value))
                    valueType = CheckExpression(walrus.Value);
            }
            else
            {
                valueType = CheckExpression(walrus.Value);
            }
        }

        // R-V: the walrus reads as the value's type when directly assignable (the rebinding
        // version), not the declared type. A rebind of `m: int | None` by `5` reads as `int32`.
        // VoidType (None) falls back to the declared type — it has no width of its own.
        var bindingType = valueType;
        if (predecessor == null)
        {
            bindingType = BestCommonType(
                new[] { ((Expression?)walrus.Value, valueType) },
                freshSlot,
                freshPosition,
                walrus,
                $"binding '{walrus.Target}'",
                new BestCommonTypeOptions(
                    AnnotateSteer: $"'{walrus.Target}: T = ...' before the walrus",
                    NoneAnnotateSteer: BindingNoneSteer(walrus.Target)));
        }
        if (predecessor != null)
        {
            var boundExisting = DeclaredBindingType(predecessor);
            if (boundExisting is not UnknownType && valueType is VoidType
                && IsAssignable(valueType, boundExisting))
            {
                bindingType = boundExisting;
            }
            else if (boundExisting is not UnknownType && valueType is not UnknownType
                && !IsAssignable(valueType, boundExisting))
            {
                // R-TA (plan-4f7aad D3): a declared binding is never narrowed (NarrowsBinding).
                if (RebindingTypeOfStore(StorePosition.Walrus, walrus.Value, valueType, boundExisting,
                        NarrowsBinding(predecessor) && HasRemoveNoneFact(walrus.Target, walrus), walrus) is not { } versionType)
                    return SemanticType.Unknown;
                bindingType = versionType;
            }
        }

        var newSymbol = NewVariable(walrus.Target, walrus.IsNameBacktickEscaped, bindingType, walrus,
            walrus.LineStart, walrus.ColumnStart, isLet: walrus.Introducer == Introducer.Let);
        if (homeless)
            _symbolTable.TryDefine(newSymbol); // refused above: defined where it can be, so its reads are not refused too
        else if (introduces)
            _symbolTable.Define(newSymbol);
        else
            _symbolTable.DefineInBlock(newSymbol);
        RecordExpressionBinding(walrus, newSymbol, predecessor, bindingType);
        _semanticInfo.SetWalrusSymbol(walrus, newSymbol);

        if (predecessor != null && DeclaredBindingType(predecessor) is var declaredType && !bindingType.Equals(declaredType))
        {
            if (LoweringForRemoveNone(declaredType) is { } lowering)
                RecordNarrowedReadLowering(walrus, lowering.Lowering);
            else if (bindingType is not UnknownType)
                RecordNarrowedReadLowering(walrus, new NarrowedReadLowering(NarrowedReadKind.Cast, bindingType));
        }

        if (walrus.Introducer == Introducer.None)
        {
            // The rest of the expression reads the stored value, whatever a condition said of the one before it.
            EndNarrowings(new[] { (walrus.Target, (Expression?)walrus.Value) });
        }

        return bindingType;
    }

    /// <summary>A call stores its <c>out</c> and <c>ref</c> arguments when it returns: what follows it reads the new values.</summary>
    private SemanticType CheckFunctionCallAndEndItsStores(FunctionCall call)
    {
        var type = CheckFunctionCall(call);
        EndStoresOf(call);
        return type;
    }

    private void EndStoresOf(FunctionCall call)
    {
        foreach (var argument in call.Arguments.Concat(call.KeywordArguments.Select(static keyword => keyword.Value)))
        {
            if (argument is ModifiedArgument stored)
                EndNarrowings(NarrowingFlowAnalysis.StoresIn(stored));
        }
    }

    /// <summary>
    /// Ends, for the rest of the expression, what its conditions said of the paths <paramref name="stores"/> store, in turn.
    /// A path that is not None stays so when the value stored to it is not.
    /// </summary>
    /// <returns>Whether a narrowing ended.</returns>
    private bool EndNarrowings(IEnumerable<(string Key, Expression? Value)> stores)
    {
        var ended = false;
        foreach (var (key, value) in stores)
        {
            var isNotNone = value != null && NarrowingFlowAnalysis.ValueIsDefinitelyNotNone(value, IsNotNone);
            var before = _currentFacts.Count;
            _currentFacts = NarrowingFlowAnalysis.After(key, isNotNone, _currentFacts);
            ended |= _narrowingContext.EndAtStore(key, isNotNone) || _currentFacts.Count < before;
        }

        return ended;
    }

    /// <summary>
    /// Whether a condition, of a statement around this expression or of the expression itself, says that the path
    /// <paramref name="value"/> is not None. None says it of a variable that a function inside stores to.
    /// </summary>
    private bool IsNotNone(Expression value)
        => ExtractNarrowingKey(value) is { } path
            && NarrowsBinding(_symbolTable.Lookup(NarrowingFlowAnalysis.PathNames(value).First().Name))
            && (HasRemoveNoneFact(path, value)
                || (_narrowingContext.TryGetNarrowing(path, source => SharesItsBindings(value, source) && (source == null || _narrowingFlow?.NameTheSame(source, value) != false), out _, out var lowering)
                    && lowering is { Kind: not NarrowedReadKind.Cast }));

    /// <summary>
    /// <see cref="EndNarrowings"/> for every store in <paramref name="evaluated"/>. What is <paramref name="repeated"/>, by
    /// a comprehension around or inside it, copies what the pass before it left, so the stores are gone through until they
    /// end nothing more.
    /// </summary>
    private void EndNarrowingsIn(IEnumerable<Node> evaluated, bool repeated = false)
    {
        var stores = evaluated.SelectMany(NarrowingFlowAnalysis.StoresIn).ToList();
        repeated |= evaluated.SelectMany(NarrowingFlowAnalysis.CollectExpressionStores).Any(static store => store is ForClause);
        while (EndNarrowings(stores) && repeated)
        {
        }
    }

    /// <summary>
    /// The type of <paramref name="expression"/>, which runs after <paramref name="earlier"/> and is checked before it: it
    /// reads what <paramref name="earlier"/> stores, which itself reads what was there.
    /// </summary>
    private SemanticType CheckAfter(Expression earlier, Expression expression)
    {
        var facts = _currentFacts;
        using var narrowings = _narrowingContext.RestoreOnDispose();
        EndNarrowingsIn(new[] { earlier });
        var type = CheckExpression(expression);
        _currentFacts = facts;
        return type;
    }

    /// <summary>
    /// Whether <paramref name="needle"/> is checked before its <paramref name="container"/>, without the slot that gives
    /// it, since it introduces a name that the container holds: <c>(let n := 2) in [n]</c>.
    /// </summary>
    private bool NeedleIsCheckedFirst(Expression needle, Expression container)
    {
        return NarrowingFlowAnalysis.CollectExpressionStores(needle).Any(store => store switch
        {
            // Two bare stores make one variable; a keyword hides the name from the container's stores too.
            WalrusExpression walrus => Holds(walrus.Target, walrus.Introducer),
            ModifiedArgument { InlineName: { } name } argument => Holds(name, argument.Introducer),
            _ => false,
        });

        bool Holds(string name, Introducer introducer)
            => (introducer != Introducer.None || _symbolTable.Lookup(name) == null)
                && NarrowingFlowAnalysis.NamesIn(container, stored: introducer != Introducer.None).Contains(name);
    }

    /// <summary>
    /// The type of <paramref name="needle"/>, which runs before its <paramref name="container"/> and is checked after it,
    /// for the <paramref name="slot"/>. It reads what was there <paramref name="before"/> the container was checked
    /// (<see cref="NamesStoredIn"/>); what follows both reads what the container left.
    /// </summary>
    private SemanticType CheckNeedleBefore(Expression container, Expression needle, SemanticType? slot, IReadOnlyList<Symbol> before)
    {
        var after = NamesStoredIn(container);
        BringIntoView(before);
        var type = CheckMembershipNeedle(needle, slot);
        BringIntoView(after);
        EndNarrowingsIn(new[] { container });
        return type;

        void BringIntoView(IReadOnlyList<Symbol> symbols)
        {
            foreach (var symbol in symbols)
            {
                if (!ReferenceEquals(_symbolTable.Lookup(symbol.Name), symbol))
                    _symbolTable.BringIntoBlock(symbol);
            }
        }
    }

    /// <summary>What the names mean, here, that a walrus or an inline <c>out</c> in <paramref name="expression"/> stores to: a variable, or a builtin.</summary>
    private IReadOnlyList<Symbol> NamesStoredIn(Expression expression)
        => NarrowingFlowAnalysis.CollectExpressionStores(expression)
            .Select(static store => store is WalrusExpression walrus ? walrus.Target : (store as ModifiedArgument)?.InlineName)
            .Intersect(NarrowingFlowAnalysis.NamesIn(expression, stored: true))
            .Select(name => name == null ? null : _symbolTable.Lookup(name)).OfType<Symbol>().Distinct().ToList();

    /// <summary>
    /// The variable an expression-position binding (walrus, inline <c>out</c>) chains to: the
    /// candidate when it is a non-const variable spelled with the same escape, else null (fresh).
    /// </summary>
    private static VariableSymbol? ExpressionRebindingPredecessor(Symbol? candidate, bool isNameBacktickEscaped)
        => candidate is VariableSymbol { IsConstant: false } variable
            && variable.IsNameBacktickEscaped == isNameBacktickEscaped
            ? variable
            : null;

    /// <summary>
    /// Records the facts every expression-position binding shares: the chain link, the
    /// <see cref="TargetBinding"/> on the binding node (<c>Rebinds</c> iff a predecessor was
    /// linked), and the variable's type.
    /// </summary>
    private void RecordExpressionBinding(Node bindingNode, VariableSymbol symbol, VariableSymbol? predecessor, SemanticType type)
    {
        if (predecessor != null)
            _semanticInfo.SetRebindingPredecessor(symbol, predecessor);
        _semanticInfo.SetTargetBinding(bindingNode, StoreTargetBinding(symbol.Name, rebinds: predecessor != null));
        SemanticBinding.SetVariableType(symbol, type);
    }

    private SemanticType CheckMatchExpression(MatchExpression matchExpr)
    {
        var outer = _symbolTable.CurrentScope;
        EnterHeader(matchExpr.Scrutinee);
        var type = CheckMatchExpressionArms(matchExpr);
        LeaveHeaders(outer);
        return type;
    }

    private SemanticType CheckMatchExpressionArms(MatchExpression matchExpr)
    {
        var scrutineeType = CheckMatchSubject(matchExpr.Scrutinee);

        SemanticType? resultType = null;
        var raisingArms = 0;

        foreach (var arm in matchExpr.Arms)
        {
            using (_narrowingContext.EnterScope())
            {
                _symbolTable.EnterScope("match-arm");
                _controlFlowDepth++;
                CheckPattern(arm.Pattern, scrutineeType);

                if (arm.Guard != null)
                    CheckGuardCondition(arm.Guard);

                if (arm.IsRaise)
                {
                    // #2190 (ruling R-DR): `case P: raise E` — the exception is checked exactly as a
                    // raise statement's (CheckRaise), the arm contributes NO type to the match
                    // expression (it never produces a value), and the throw lowering is recorded
                    // for the emitter (Rule 2).
                    CheckExpression(arm.Result);
                    RequireRaisedValueIsException(arm.Result);
                    _semanticInfo.SetMatchArmLowering(arm.Pattern, new MatchArmLowering(OmitUnreachableDiscard: false, Throws: true));
                    raisingArms++;
                    _controlFlowDepth--;
                    _symbolTable.ExitScope();
                    continue;
                }

                var armType = CheckExpression(arm.Result);

                if (resultType == null)
                {
                    resultType = armType;
                }
                else if (!IsAssignable(armType, resultType) && armType is not UnknownType)
                {
                    // Try the reverse direction
                    if (IsAssignable(resultType, armType))
                    {
                        resultType = armType; // widen
                    }
                    else
                    {
                        AddError(
                            $"Match expression arm type '{armType.GetDisplayName()}' is incompatible with previous arm type '{resultType.GetDisplayName()}'",
                            arm.Result, code: DiagnosticCodes.Semantic.TypeMismatch);
                    }
                }

                _controlFlowDepth--;
                _symbolTable.ExitScope();
            }
        }

        // P13 D5: if the LAST arm is an unguarded trailing catch-all (wildcard / bare binding) and the
        // preceding unguarded arms are exhaustive UNDER THE EMITTED LOWERING (synthetic Result/Optional
        // deconstruct-to-bool, or a NullableType payload+null), then C#'s switch-expression
        // exhaustiveness proves that arm unreachable — CS8510 behind SPY0908. Record the omit fact so
        // the emitter drops it (Rule 2). A user union lowers to closed case types C# cannot prove, so
        // this fires only for the provable lowerings and the user-union discard is kept.
        if (scrutineeType is not UnknownType && matchExpr.Arms.Length >= 2)
        {
            var last = matchExpr.Arms[^1];
            bool trailingCatchAll = last.Guard == null
                && last.Pattern is (WildcardPattern or BindingPattern)
                && ExhaustivenessHelper.IsTotal(last.Pattern, _semanticInfo);
            if (trailingCatchAll
                && ExhaustivenessHelper.IsCSharpProvablyExhaustive(
                    scrutineeType,
                    matchExpr.Arms.Take(matchExpr.Arms.Length - 1).Select(a => (a.Pattern, a.Guard)),
                    _semanticInfo))
            {
                // Keep a recorded Throws (#2190): an omitted arm is never emitted either way.
                var recorded = _semanticInfo.GetMatchArmLowering(last.Pattern) ?? new MatchArmLowering(OmitUnreachableDiscard: false);
                _semanticInfo.SetMatchArmLowering(last.Pattern, recorded with { OmitUnreachableDiscard = true });
            }
        }

        // #2190: a match expression takes its type from its value-producing arms only — there is no
        // slot-directed typing of a match expression (the arms alone decide, see above), so when
        // EVERY arm raises there is no type to give it. Refused rather than typed `void` (which would
        // surface as a confusing assignment/return mismatch); C# likewise has no natural type for a
        // switch expression whose arms all throw (CS8506).
        if (resultType == null && raisingArms > 0 && raisingArms == matchExpr.Arms.Length)
        {
            AddError(
                "Every arm of this match expression raises, so it has no value: a match expression takes "
                + "its type from its non-raising arms. Use a match statement whose cases raise",
                matchExpr, code: DiagnosticCodes.Semantic.InvalidRaise);
            return SemanticType.Unknown;
        }

        return resultType ?? SemanticType.Void;
    }

    /// <summary>The body of the module being checked: the top-level statements whose order D6 compares.</summary>
    private System.Collections.Immutable.ImmutableArray<Statement> _loadTimeModuleBody;

    /// <summary>The reads D6 refused. A call of one is error recovery, so it does not dispatch on the declaration.</summary>
    private readonly HashSet<Identifier> _loadTimeAmbiguousReads = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// N2 at module level (plan-777361 D6, R-LJ). A bare read evaluated at load, of a builtin name its module declares at
    /// or after the reader, is one SPY0619. A read is evaluated at load when it sits in a module-level or class-level
    /// initializer or default, never in a function body nor in a generator expression's body
    /// (<see cref="IsReadEvaluatedAtLoad"/>). Python's top-to-bottom reading finds the builtin there, because
    /// the module has not bound the name yet, and scope (N1) finds the module's declaration. The facts all come from the
    /// symbol table:
    /// <list type="bullet">
    /// <item>the read bound a symbol of this module's own scope;</item>
    /// <item>the name also resolves as a builtin in the registry, or the module refused an explicit import of it. An import
    /// its module redeclares stays the import's SPY0204 (R-LJ): such a read is marked error recovery and reports nothing
    /// of its own;</item>
    /// <item>the module's first declaration of the name stands in the reader's top-level statement or a later one;</item>
    /// <item>no function-like scope, and no generator expression's body, lies between the read and the module.</item>
    /// </list>
    /// Returns true when the read was refused and reported. The read is then marked as error recovery, so the call or
    /// the constant position around it reports nothing more.
    /// </summary>
    private bool TryRefuseLoadTimeReadOfRedeclaredBuiltin(Identifier id, Symbol symbol)
    {
        // The cheap position test first: a read in a function body is never evaluated at load, and the scope walk below
        // is the costly part. Every predicate here is pure, so the order decides nothing but the cost.
        var registry = _symbolTable.BuiltinRegistry;
        if (_loadTimeModuleBody.IsDefaultOrEmpty
            || registry.IsBuiltinSymbol(symbol)
            || !string.Equals(symbol.DeclaringFilePath, _currentFilePath, StringComparison.Ordinal)
            || !IsReadEvaluatedAtLoad()
            || _symbolTable.Resolve(id.Name) is not { DeclaringScope: { } declaringScope } resolution
            || !ReferenceEquals(resolution.Bound, symbol)
            || declaringScope.Kind != SymbolTable.ScopeKind.Module)
        {
            return false;
        }

        // The outer binding python reads at load: an import of the name, or the builtin. An import the module redeclares
        // was refused at the import (SPY0204), so its record is the refused one; the declaration holds the name.
        bool redeclaresImport = declaringScope.LookupRefusedImportBinding(id.Name) != null;
        if (!redeclaresImport && registry.GetFunction(id.Name) == null && registry.GetType(id.Name) == null)
            return false;

        var declarations = symbol is FunctionSymbol
            && declaringScope.LookupFunctionOverloads(id.Name, searchParent: false) is { Count: > 0 } overloads
                ? overloads.Cast<Symbol>()
                : new[] { symbol };
        int? declarationIndex = null;
        foreach (var declaration in declarations)
        {
            if (declaration.EffectiveNameLine is not { } line || declaration.EffectiveNameColumn is not { } column)
                return false;
            var index = TopLevelStatementIndexAt(line, column);
            declarationIndex = declarationIndex is { } earliest ? Math.Min(earliest, index) : index;
        }

        var readerIndex = TopLevelStatementIndexAt(id.LineStart, id.ColumnStart);
        if (declarationIndex is not { } declared || readerIndex < 0 || declared < readerIndex)
            return false;

        // An import its module redeclares is refused (SPY0204, R-LJ). That refusal is the program's one verdict, so the read
        // reports nothing of its own and is not typed by the declaration.
        if (redeclaresImport)
        {
            MarkExpressionAsErrorRecovery(id,
                ErrorRecoveryReason.AlreadyReported(
                    "a load-time read of an import its module redeclares, already refused (SPY0204, R-LJ)"));
            _loadTimeAmbiguousReads.Add(id);
            return true;
        }

        RefuseExpression(id, DescribeLoadTimeReadOfRedeclaredBuiltin(id.Name, symbol, isSelfRead: declared == readerIndex),
            "a load-time read of a builtin its module declares at or after the reader (SPY0619, N2, R-LJ)",
            code: DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead);
        _loadTimeAmbiguousReads.Add(id);
        return true;
    }

    /// <summary>
    /// Whether the read being checked is evaluated at load: no function-like scope (a function, method, lambda or accessor
    /// body) and no generator expression's body lies between it and the module. A type body, an initializer, a block, a
    /// list, set or dict comprehension and a generator expression's first iterable are evaluated where they stand. A
    /// default is checked in its function's declaring scope, so a module function's default is evaluated at load, and a
    /// nested function's default is evaluated in the enclosing body.
    /// <para>A generator expression's body — its element, its conditions and every iterable after the first — is a
    /// deferred body: it runs when the generator is iterated, never where it is written, so it reads the binding scope
    /// gives, as C# binds the lowered iterator's lambdas (owner ruling, 2026-11-30, on P78's final verification). Python
    /// agrees whenever the generator is consumed after the declaration.</para>
    /// </summary>
    private bool IsReadEvaluatedAtLoad()
    {
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            switch (scope.Kind)
            {
                case SymbolTable.ScopeKind.Module:
                    return true;
                case SymbolTable.ScopeKind.Block when scope.IsComprehensionBody && scope.Name == GeneratorExpressionScopeName:
                    return false;
                case SymbolTable.ScopeKind.TypeBody:
                case SymbolTable.ScopeKind.Block:
                case SymbolTable.ScopeKind.Transparent:
                case SymbolTable.ScopeKind.InitializerHost:
                    continue;
                case SymbolTable.ScopeKind.FunctionLike:
                    return false;
                case null:
                    // An unclassified scope is the roster guard's red, never a refusal here.
                    return false;
            }
        }

        return false;
    }

    /// <summary>The scope name <see cref="CheckGeneratorExpression"/> enters, which <see cref="SymbolTable.ClassifyScope"/>
    /// classifies as a block.</summary>
    private const string GeneratorExpressionScopeName = "generator-expression";

    /// <summary>The index of the module's top-level statement that holds the position, or -1 before the first one.</summary>
    private int TopLevelStatementIndexAt(int line, int column)
    {
        var index = -1;
        for (var i = 0; i < _loadTimeModuleBody.Length; i++)
        {
            var statement = _loadTimeModuleBody[i];
            if ((statement.LineStart, statement.ColumnStart).CompareTo((line, column)) > 0)
                break;
            index = i;
        }

        return index;
    }

    /// <summary>The SPY0619 text for D6, in the one N2 sentence (<see cref="OrderScopeAmbiguityText"/>).</summary>
    private string DescribeLoadTimeReadOfRedeclaredBuiltin(string name, Symbol declaration, bool isSelfRead)
    {
        // The read is evaluated at load (IsReadEvaluatedAtLoad), so no function-like scope lies between it and the module,
        // and the classifier never answers a method or lambda body here. A comprehension's body is one: ReadPositionPhrase
        // words it for "not visible by bare name inside ...", and this sentence takes the noun ("ambiguous in ...").
        var phrase = ClassifyClassBodyReadPosition() switch
        {
            { Position: ClassBodyReadPosition.ComprehensionBody } => "a comprehension's body",
            { } reader => ReadPositionPhrase(reader),
            null => _initializerOwner is { Slot: ClassBodyReadSlot.Parameter }
                ? "a parameter default"
                : "a module-level initializer",
        };
        var noun = declaration switch
        {
            VariableSymbol { IsConstant: true } => "'const'",
            VariableSymbol { IsModuleProperty: true } => "property",
            VariableSymbol => "variable",
            FunctionSymbol => "function",
            TypeAliasSymbol => "type alias",
            TypeSymbol => "type",
            _ => "declaration",
        };
        var scope = isSelfRead
            ? $"the module's '{name}' is the {noun} whose declaration holds the read, so the read is of itself"
            : $"the module's '{name}' is a {noun} {DeclaredLaterPhrase} than the read";
        return OrderScopeAmbiguityText(name, phrase, scope, $"the builtin '{name}'", $"the builtin '{name}'", "the module",
            $"the module's '{name}'",
            $"Write 'builtins.{name}' (after 'import builtins') to read the builtin, or rename the module's '{name}'");
    }

    /// <summary>
    /// Resolves a backtick-escaped identifier (e.g., `System`) to a synthetic ModuleSymbol
    /// representing a .NET namespace, without requiring an explicit import statement.
    /// Returns null if the identifier doesn't map to a known .NET namespace.
    /// </summary>
    private SemanticType? TryResolveInlineClrNamespace(Identifier id)
    {
        if (!ModuleRegistry!.IsNetNamespace(id.Name))
            return null;

        var netNamespace = ModuleRegistry.GetNetNamespace(id.Name);
        if (netNamespace == null)
            return null;

        var moduleSymbol = new ModuleSymbol
        {
            Name = id.Name,
            Kind = SymbolKind.Module,
            FilePath = $".net:{id.Name}",
            IsNetModule = true,
            NetNamespaceName = netNamespace,
            IsNameBacktickEscaped = true
        };

        foreach (var typeSymbol in ModuleRegistry.GetNamespaceTypes(id.Name))
            moduleSymbol.Exports.Add(typeSymbol.Name, typeSymbol);

        _symbolTable.TryDefine(moduleSymbol);
        _semanticInfo.SetIdentifierSymbol(id, moduleSymbol);

        return new ModuleType { Symbol = moduleSymbol };
    }
}
