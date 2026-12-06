using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: Statement checking (assignments, control flow, try/catch)
/// </summary>
internal partial class TypeChecker
{
    private void CheckAssignment(Assignment assignment)
    {
        // First, validate that the assignment target is a valid assignable expression
        // Valid targets: Identifier, MemberAccess (attribute), IndexAccess, TupleLiteral (unpacking)
        // Invalid targets: FunctionCall, Literal, BinaryExpression, etc.
        // The target is canonical (no redundant parentheses) — see AstHelper.CanonicalizeStoreTarget.
        if (FirstInvalidAssignmentTarget(assignment.Target) is { } invalidTarget)
        {
            // SPY0225 names the sub-expression that cannot be assigned to, not the group it sits
            // in: `a, f() = t` and `[a, f()] = t` used to report "expression" for the whole tuple
            // because the description was taken from the outermost node, and the canonicalized
            // list display is a TupleLiteral, so even the `ListLiteral => "list literal"` arm was
            // unreachable from a target position (#1841, #1733).
            AddError(InvalidAssignmentTargetMessage(invalidTarget),
                invalidTarget.LineStart, invalidTarget.ColumnStart, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                span: invalidTarget.Span);
            return;
        }

        // Validate that 'self' cannot be reassigned
        if (assignment.Target is Identifier selfId && selfId.Name == PythonNames.Self)
        {
            AddError("Cannot reassign 'self'",
                assignment.LineStart, assignment.ColumnStart, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                span: assignment.Span);
            return;
        }

        // The one bare-store seam (N6, plan-074752 D3; the class-scope rule, #1786, R-Y): a bare
        // STORE that would cross a function boundary undeclared, or names an enclosing class body's
        // member, is refused by name, in EVERY assignment form. Before the target is resolved,
        // because the augmented and '??=' forms read their target first and would otherwise report
        // the READ code (SPY0200) for a write, and before the 'in' parameter check, which is the
        // same function's (an enclosing function's 'in' parameter is a crossing). A `let` target is
        // exempt: it is the explicit new local the refusals' steers ask for (#1974).
        if (assignment.Target is Identifier bareStoreTarget
            && !assignment.IsLet
            && TryRefuseBareStore(
                bareStoreTarget.Name, bareStoreTarget,
                assignment.Operator switch
                {
                    AssignmentOperator.Assign => BareStoreForm.Plain,
                    AssignmentOperator.NullCoalesceAssign => BareStoreForm.CoalesceAssign,
                    _ => BareStoreForm.Augmented,
                },
                assignment.LineStart, assignment.ColumnStart, assignment.Span))
        {
            return;
        }

        // Validate that 'in' parameters cannot be reassigned. A declared store validates against the
        // declared binding (plan-4f7aad D2): an 'in' parameter of the holder is a nearer binding of the
        // spelling, not the binding the store writes.
        if (assignment.Target is Identifier inParamId)
        {
            var sym = StoreValidationBinding(inParamId.Name);
            if (sym is VariableSymbol vs && vs.IsParameter && vs.ParameterModifier == Parser.Ast.ParameterModifier.In)
            {
                AddError($"Cannot reassign 'in' parameter '{inParamId.Name}'",
                    assignment.LineStart, assignment.ColumnStart, code: DiagnosticCodes.Semantic.InParameterReassignment,
                    span: assignment.Span);
                return;
            }
        }

        // The store REACHES a module variable a class body shadows: the write-through goes to the
        // module slot, and a bare name in the emitted C# would write the field instead (#1786). A
        // `let` store reaches no module slot — it declares a fresh local (#1974).
        if (assignment.Target is Identifier shadowedStoreTarget && !assignment.IsLet)
            RecordModuleAccessCrossingClassMember(shadowedStoreTarget.Name, shadowedStoreTarget);

        // Handle tuple unpacking: x, y = expr  or  first, *rest = items
        if (assignment.Operator == AssignmentOperator.Assign && assignment.Target is TupleLiteral targetTuple)
        {
            // Check for star expression (rest pattern) — always needs the whole-expression check.
            bool hasStar = targetTuple.Elements.Any(e => e is StarExpression);

            // Tuple-literal RHS with matching arity: DON'T check the whole tuple first.
            // Each element is checked under its target's declared slot in
            // CheckTupleUnpackingElements, so Some(5)/None() see the expected type and
            // don't produce premature SPY0227 (#1785, #1707).
            var elemNodes = hasStar ? null : TupleLiteralElements(assignment.Value);
            if (elemNodes != null && elemNodes.Count == targetTuple.Elements.Length)
            {
                // Provide placeholder types — each element is checked from its source node.
                // The placeholders are only reached when both source node AND declared slot
                // are absent (new variable with no literal), so Unknown is safe.
                var placeholderTypes = Enumerable
                    .Repeat(SemanticType.Unknown, elemNodes.Count).ToList();
                CheckTupleUnpackingElements(
                    targetTuple.Elements, placeholderTypes, elemNodes, introduces: assignment.IsLet);

                // Build the tuple's recorded type from the individually-checked elements.
                RecomposeTupleLiteralType(assignment.Value, elemNodes);

                return;
            }

            if (hasStar)
            {
                // The one unpacking routine owns the star rule at every depth and position (#1846);
                // it re-derives the source from the RHS so a bare `None` element types under its
                // target's declared slot instead of as void (#1707).
                CheckUnpackingTargets(targetTuple.Elements, SemanticType.Unknown,
                    UnpackingPosition.Assignment,
                    assignment.LineStart, assignment.ColumnStart, assignment.Span,
                    valueNode: assignment.Value, introduces: assignment.IsLet);
                return;
            }

            // Non-literal RHS: check the whole expression first.
            var tupleValueType = CheckExpression(assignment.Value);

            // Value must be a tuple type
            if (tupleValueType is not TupleType tupleType2)
            {
                AddError(UnpackNonTupleMessage(tupleValueType.GetDisplayName(), UnpackingPosition.Assignment),
                    assignment.LineStart, assignment.ColumnStart, code: DiagnosticCodes.Semantic.InvalidTupleUnpacking,
                    span: assignment.Span);
                return;
            }

            // Check element count matches
            if (targetTuple.Elements.Length != tupleType2.ElementTypes.Count)
            {
                AddError(UnpackArityMessage(tupleType2.ElementTypes.Count, targetTuple.Elements.Length, UnpackingPosition.Assignment),
                    assignment.LineStart, assignment.ColumnStart, code: DiagnosticCodes.Semantic.InvalidTupleUnpacking,
                    span: assignment.Span);
                return;
            }

            // Type-check each unpacking element (supports nested tuple targets). The RHS element
            // NODES travel with the types so each element is a store the seam can classify by
            // value shape, not a bare type comparison (#1698, #1701).
            CheckTupleUnpackingElements(
                targetTuple.Elements, tupleType2.ElementTypes, elemNodes, introduces: assignment.IsLet);

            return;
        }

        // Check if this is a simple assignment to an identifier (type inference and redefinition case)
        if (assignment.Operator == AssignmentOperator.Assign && assignment.Target is Identifier targetId)
        {
            // A hoisted def/class with this name makes the assignment a duplicate definition,
            // not a rebinding — Scope.Define would throw on the collision.
            if (TryReportNonVariableRedefinition(targetId.Name, assignment.LineStart, assignment.ColumnStart, assignment.Span))
                return;

            // The one introduce-vs-write-through decision (#1974): a bare store chains to the
            // nearest existing variable in any scope and is refused on a const; a `let` store is
            // fresh and is refused only by a same-scope const.
            var store = StatementStorePredecessor(targetId.Name, introduces: assignment.IsLet);
            if (store.RefusedConstant != null)
            {
                ReportStatementStoreToConstant(targetId.Name, assignment.IsLet, reassignSuffix: "",
                    assignment.LineStart, assignment.ColumnStart, assignment.Span);
                return;
            }

            var storePredecessor = store.Predecessor;
            var storeTarget = storePredecessor != null ? DeclaredBindingType(storePredecessor) : SemanticType.Unknown;
            SemanticType inferredType;
            using (EnterStore(StorePosition.PlainStore, storeTarget, assignment.Value))
                inferredType = CheckExpression(assignment.Value);
            inferredType = CheckLambdaBindingInferable(assignment.Value, inferredType);

            var boundType = NativeCollectionForm(inferredType);
            RecordSequenceMaterialization(assignment.Value, inferredType, boundType);
            inferredType = boundType;

            if (inferredType is VoidType)
            {
                if (storePredecessor != null && storeTarget is not UnknownType)
                {
                    if (IsAssignable(SemanticType.Void, storeTarget))
                    {
                        inferredType = storeTarget;
                    }
                    else
                    {
                        CheckStore(StorePosition.PlainStore, assignment.Value, inferredType, storeTarget,
                            assignment, assignment.Value.Span);
                        return;
                    }
                }
                else if (inferredType is VoidType)
                {
                    var resolved = BestCommonType(
                        new[] { ((Expression?)assignment.Value, inferredType) },
                        null, StorePosition.PlainStore, assignment,
                        $"'{targetId.Name}'",
                        new BestCommonTypeOptions(
                            AnnotateSteer: $"'{targetId.Name}: T = ...'",
                            NoneAnnotateSteer: BindingNoneSteer(targetId.Name)));
                    if (resolved is UnknownType)
                        return;
                    inferredType = resolved;
                }
            }

            // The seam predecessor is the store predecessor, WHATEVER scope declared it: the same
            // scope, an enclosing block, the enclosing function (closure), or the module. A bare
            // `x = value` inside a function whose name exists at module level is a write-through
            // store into the module slot (variable_scoping.md §Write-Through Assignment: "Assignment
            // to a name that already exists in an enclosing scope writes through to it — no
            // `nonlocal` keyword needed … To create a new local that shadows an outer name, use an
            // annotated declaration"), and the emitter already assigns the static field — so a
            // module-level exclusion here left the seam skipped while the write went through:
            // `x: int = 42; def bump(): x = "s"` ICEd CS0029 and `d: int? = Some(1); def f(): d = 5`
            // ran through the retired implicit operator (#1768).
            if (storePredecessor != null && storeTarget is not UnknownType
                && inferredType is not UnknownType
                && !IsAssignable(inferredType, storeTarget))
            {
                // R-T: when the target is narrowed and the declared type is a wrapper,
                // classify against the payload first — a payload-accepted value re-wraps.
                var payloadType = storeTarget is OptionalType opt ? opt.UnderlyingType
                    : storeTarget is NullableType { IsValueType: true } nt ? nt.UnderlyingType
                    : (SemanticType?)null;

                // R-TA (plan-4f7aad D3): a declared binding is never narrowed, so its store is judged against the
                // declared wrapper, as an un-narrowed store is.
                if (payloadType != null
                    && NarrowsBinding(storePredecessor)
                    && HasRemoveNoneFact(targetId.Name)
                    && (IsAssignable(inferredType, payloadType)
                        || IsAcceptedVerdict(ClassifyStore(StorePosition.PlainStore, assignment.Value, inferredType, payloadType))))
                {
                    // The payload type on the rebinding is the store-wrap fact: the lowering pass
                    // derives IrOptionalStoreWrap from it (P82 #2443).
                    inferredType = ClassifyStore(StorePosition.PlainStore, assignment.Value, inferredType, payloadType) switch
                    {
                        StoreVerdict.AcceptedFloat32Narrowing => SemanticType.Float32,
                        StoreVerdict.AcceptedDecimalNarrowing => SemanticType.Decimal,
                        _ => payloadType,
                    };
                }
                else
                {
                    if (!CheckStore(StorePosition.PlainStore, assignment.Value, inferredType, storeTarget,
                            assignment, assignment.Span))
                        return;
                    inferredType = ClassifyStore(StorePosition.PlainStore, assignment.Value, inferredType, storeTarget) switch
                    {
                        StoreVerdict.AcceptedFloat32Narrowing => SemanticType.Float32,
                        StoreVerdict.AcceptedDecimalNarrowing => SemanticType.Decimal,
                        _ => storeTarget,
                    };
                }
            }

            // Create a new variable symbol with the inferred type (or redefine existing)
            var newSymbol = new VariableSymbol
            {
                Name = targetId.Name,
                Kind = SymbolKind.Variable,
                Type = inferredType,
                IsConstant = false,
                IsNameBacktickEscaped = targetId.IsNameBacktickEscaped,
                DeclarationLine = assignment.LineStart,
                DeclarationColumn = assignment.ColumnStart,
                NameDeclarationLine = targetId.LineStart,
                NameDeclarationColumn = targetId.ColumnStart,
                AccessLevel = AccessLevel.Public,
                DeclarationSpan = assignment.Span,
                DeclaringFilePath = _currentFilePath
            };
            _symbolTable.Define(newSymbol);
            if (assignment.IsLet)
                RecordLetBinding(newSymbol);

            // Link the rebinding — same scope or cross-scope write-through (owner ruling option 1).
            // A `let` store has no predecessor: a fresh chain root (#1974).
            var predecessor = storePredecessor;
            if (predecessor != null && !ReferenceEquals(predecessor, newSymbol))
            {
                _semanticInfo.SetRebindingPredecessor(newSymbol, predecessor);
            }

            _semanticInfo.SetTargetBinding(targetId, StoreTargetBinding(targetId.Name, rebinds: predecessor != null));

            SemanticBinding.SetVariableType(newSymbol, inferredType);
            _semanticInfo.SetIdentifierSymbol(targetId, newSymbol);

            // Cache the expression type for the identifier
            _semanticInfo.SetExpressionType(targetId, inferredType);
            if (inferredType is UnknownType)
            {
                MarkExpressionAsErrorRecovery(targetId,
                    ErrorRecoveryReason.Propagated("the assigned value's type"));
            }
            return;
        }

        // Check if the assignment target is an event member access
        if (assignment.Target is MemberAccess eventMa)
        {
            var eventSymbol = TryResolveEventAccess(eventMa);
            if (eventSymbol != null)
            {
                if (assignment.Operator == AssignmentOperator.Assign)
                {
                    // Direct assignment to events is not allowed from outside
                    AddError(
                        $"Cannot assign directly to event '{eventMa.Member}'. Use '+=' to subscribe or '-=' to unsubscribe.",
                        assignment.LineStart, assignment.ColumnStart,
                        DiagnosticCodes.Semantic.DirectEventAssignment,
                        assignment.Span);
                    return;
                }

                if (assignment.Operator == AssignmentOperator.PlusAssign
                    || assignment.Operator == AssignmentOperator.MinusAssign)
                {
                    // Mark as event access for codegen
                    _semanticInfo.MarkAsEventAccess(assignment.Target);

                    // Type-check the handler value
                    var handlerType = CheckExpression(assignment.Value);

                    // Verify handler type matches event type (if event type is resolved)
                    // Use IsAssignable (not IsAssignableTo) to handle FunctionType-to-delegate
                    // structural compatibility (e.g., a function with matching signature can
                    // subscribe to an event whose type is a named delegate).
                    if (eventSymbol.Type is not UnknownType && handlerType is not UnknownType)
                    {
                        if (!IsAssignable(handlerType, eventSymbol.Type))
                        {
                            AddError(
                                $"Handler type '{handlerType.GetDisplayName()}' is not compatible with event type '{eventSymbol.Type.GetDisplayName()}'",
                                assignment.Value.LineStart, assignment.Value.ColumnStart,
                                DiagnosticCodes.Semantic.EventHandlerTypeMismatch,
                                assignment.Value.Span);
                        }
                    }
                    return;
                }

                // Other augmented operators are not valid on events
                AddError(
                    $"Events only support '+=' and '-=' operators",
                    assignment.LineStart, assignment.ColumnStart,
                    DiagnosticCodes.Semantic.EventUnsupportedOperator,
                    assignment.Span);
                return;
            }
        }

        // `??=` is a store into the LEFT slot, decided by the store seam at
        // StorePosition.CoalesceAssign for every target kind — never the augmented operator path
        // (plan-757fbb Decision 6, #1767).
        if (assignment.Operator == AssignmentOperator.NullCoalesceAssign)
        {
            CheckNullCoalesceAssignment(assignment);
            return;
        }

        // Check target and value types. An index-access target is checked in STORE position (#1620).
        // A plain-store target is typed by its DECLARATION: a member access in store position takes
        // no read narrowing (`assert b.v is not None; b.v = None` writes the declared `str | None`),
        // so the check and the expectation (`self.x = Some(v)` inside `if self.x is not None:`) both
        // see the declared slot — every receiver, not only `self`, and every declared type (#1706).
        // An augmented target is also read, so it keeps the narrowed read.
        SemanticType targetType;
        using (ScopedValue.Push(ref _indexStoreTarget, IndexStoreTarget.Of(assignment)))
        using (ScopedValue.Push(ref _plainStoreTarget,
            assignment.Operator == AssignmentOperator.Assign ? assignment.Target : null))
            targetType = CheckExpression(assignment.Target);
        var assignmentTargetType = targetType;
        // Set expected type for constructor inference (Some/None()/Ok/Err)
        SemanticType valueType;
        using (EnterStore(StorePosition.PlainStore, assignmentTargetType, assignment.Value))
            valueType = CheckExpression(assignment.Value);

        // Handle augmented assignment operators (+=, -=, *=, /=, //=, %=, **=, &=, |=, ^=, <<=, >>=)
        if (assignment.Operator != AssignmentOperator.Assign)
        {
            if (assignment.Target is TupleLiteral augTuple)
            {
                var kind = augTuple.IsListDisplay ? "list display" : "tuple";
                AddError($"Augmented assignment is not supported on a {kind} target",
                    assignment.Target.LineStart, assignment.Target.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                    span: assignment.Span);
                return;
            }

            // Check if trying to use augmented assignment on a constant: the binding the store writes,
            // the declared one under a declaration (plan-4f7aad D2), never a nearer const of the spelling.
            if (assignment.Target is Identifier augTargetId)
            {
                var symbol = StoreValidationBinding(augTargetId.Name);
                if (symbol is VariableSymbol varSym && varSym.IsConstant)
                {
                    AddError($"Cannot use augmented assignment on constant variable '{augTargetId.Name}'",
                        assignment.LineStart, assignment.ColumnStart, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                        span: assignment.Span);
                    return;
                }
            }

            var classified = AugmentedCollectionAssignment.Classify(assignment, targetType);

            if (classified is not null
                && _semanticInfo.GetNarrowedReadLowering(assignment.Target)
                    is { Kind: NarrowedReadKind.Cast })
            {
                var targetName = assignment.Target is Identifier id ? id.Name : assignment.Target.ToString();
                AddError(
                    $"Cannot use augmented assignment on isinstance-narrowed receiver '{targetName}' "
                    + $"— rebind through a typed local: `items: list[int] = {targetName}; items += [4]`",
                    assignment.LineStart, assignment.ColumnStart,
                    code: DiagnosticCodes.Semantic.NarrowedReceiverAugAssign,
                    span: assignment.Span);
                return;
            }

            // Collection-mutation path (#1682): validate the RHS against the mutator's Python
            // contract — no InferBinaryOpType needed. The mutation itself is not recorded here: the
            // lowering pass derives it from the same Classify over the target's recorded type
            // (IrCollectionMutation, P82 #2443).
            if (classified is not null)
            {
                if (targetType is not UnknownType && valueType is not UnknownType)
                    ValidateCollectionMutationRhs(classified, assignment, targetType, valueType);
                return;
            }

            // The RHS's value SHAPE converts to the target's type before the operator question —
            // the SAME pre-step the binary site applies (EffectiveOperandTypes, §10.2.11), plus the
            // float32/decimal literal arms the seam admits at every other store position
            // (Decision 6, ruled A). Without the second half, `f: float32 = 1.0; f += 1.0` was
            // SPY0220 and `d: decimal = 1.5; d += 1.5` was SPY0222 while both run at a declaration.
            var effectiveValueType = valueType;
            if (assignment.Operator is not (AssignmentOperator.LeftShiftAssign or AssignmentOperator.RightShiftAssign))
            {
                if (AugmentedBinaryOperator(assignment.Operator) is { } binaryOp)
                {
                    // Only the RIGHT operand can move: the left is the assignment target, which is
                    // never a constant expression (a const cannot be augment-assigned).
                    effectiveValueType = EffectiveOperandTypes(
                        binaryOp, assignment.Target, targetType, assignment.Value, valueType).right;
                }

                var literalVerdict = ClassifyStore(
                    StorePosition.Augmented, assignment.Value, valueType, targetType);
                if (literalVerdict is StoreVerdict.AcceptedFloat32Narrowing
                    or StoreVerdict.AcceptedDecimalNarrowing)
                {
                    ApplyAcceptedVerdict(
                        StorePosition.Augmented, literalVerdict, assignment.Value, valueType, targetType);
                    effectiveValueType = literalVerdict == StoreVerdict.AcceptedFloat32Narrowing
                        ? SemanticType.Float32
                        : SemanticType.Decimal;
                }
            }

            // PEP 675: a LiteralString IS a str at the operator level, and
            // `LiteralString + LiteralString` stays literal (#1731). Asking the operator question of
            // `str` lets the seam decide the RESULT — admitted when the RHS is literal-derived,
            // refused when it is not — instead of refusing the operator itself.
            var operatorTargetType = targetType is LiteralStringType ? SemanticType.Str : targetType;

            var resultType = _typeInference.InferAugmentedAssignmentType(
                assignment.Operator,
                operatorTargetType,
                effectiveValueType);

            if (resultType == null)
            {
                if (targetType is not UnknownType && valueType is not UnknownType)
                {
                    ReportUnsupportedBinaryOperator(assignment,
                        GetAssignmentOperatorSymbol(assignment.Operator), targetType, valueType);
                }
                return;
            }

            // The augmented-narrowing decision — one point, every target kind, every operator
            // (#1666). `TryNarrowAugmentedResult` is C#'s §12.21.4 rule; when it declines, the
            // SPY0220 below is the answer, and it is the same answer for `x8 += i` (a variable
            // RHS) and `x8 += 300` (an out-of-range constant) as it was before the rule existed.
            SemanticType? narrowTo = null;
            if (!IsAssignable(resultType, targetType))
            {
                narrowTo = TryNarrowAugmentedResult(
                    assignment.Operator, targetType, valueType, resultType, assignment.Value);

                if (narrowTo == null)
                {
                    // The seam owns this position's admission AND its refusal (Decision 1): a
                    // result it admits by value shape — a literal-derived `str` into a
                    // `LiteralString` slot — needs no cast, and a refusal carries the seam's steers
                    // under the Augmented message template, which is the text this site used to
                    // format by hand.
                    CheckStore(StorePosition.Augmented, assignment.Value, resultType, targetType,
                        assignment, assignment.Span);
                }
            }

            // Record operator lowering for augmented assignments (#1623).
            if (assignment.Operator == AssignmentOperator.SlashAssign
                && ClassifyTrueDivision(targetType, valueType, resultType, assignment.Value, ConstantLookup) is { } divisionKind)
            {
                _semanticInfo.SetOperatorLowering(assignment, new OperatorLowering(divisionKind));
            }

            if (assignment.Operator is AssignmentOperator.LeftShiftAssign or AssignmentOperator.RightShiftAssign
                && TypeUtils.IsInteger(valueType) && valueType != SemanticType.Int
                && targetType is not UserDefinedType and not GenericType)
            {
                _semanticInfo.SetOperatorLowering(assignment,
                    new OperatorLowering(OperatorLoweringKind.ShiftCountCastToInt));
            }

            // `x *= n` reads the same string-repeat tag family as the binary form (#1623): the
            // target is the string (StrLeft) or the count (StrRight — refused above as a str
            // result assigned to a non-str target, but classified identically all the same).
            if (assignment.Operator == AssignmentOperator.StarAssign && targetType == SemanticType.Str)
            {
                _semanticInfo.SetOperatorLowering(assignment,
                    new OperatorLowering(OperatorLoweringKind.StringRepeatStrLeft));
            }
            else if (assignment.Operator == AssignmentOperator.StarAssign && valueType == SemanticType.Str)
            {
                _semanticInfo.SetOperatorLowering(assignment,
                    new OperatorLowering(OperatorLoweringKind.StringRepeatStrRight));
            }

            if (assignment.Operator == AssignmentOperator.PowerAssign
                && ClassifyIntegerPower(targetType, valueType) is { } powKind)
            {
                _semanticInfo.SetOperatorLowering(assignment, new OperatorLowering(powKind));
            }

            // `//=` and `%=` read the same tags as their binary forms, from the ONE classifier
            // the binary site uses (#1658) — target is the left operand, value the right.
            var flooredOp = assignment.Operator switch
            {
                AssignmentOperator.DoubleSlashAssign => BinaryOperator.FloorDivide,
                AssignmentOperator.PercentAssign => BinaryOperator.Modulo,
                _ => (BinaryOperator?)null,
            };
            if (flooredOp is { } floored
                && ClassifyFlooredArithmetic(floored, targetType, valueType) is { } flooredKind)
            {
                _semanticInfo.SetOperatorLowering(assignment, new OperatorLowering(flooredKind));
            }

            if (narrowTo != null)
            {
                var existing = _semanticInfo.GetOperatorLoweringForIr(assignment);
                var kind = existing?.Kind ?? OperatorLoweringKind.Native;
                _semanticInfo.SetOperatorLowering(assignment, new OperatorLowering(kind, narrowTo));
            }

            // R-T: an augmented result on a narrowed Optional identifier re-wraps; the lowering pass
            // derives the wrap (IrOptionalStoreWrap, P82 #2443) from the target's declared slot.
            return;
        }

        var storePos = assignment.Target is MemberAccess
            ? StorePosition.MemberStore
            : StorePosition.IndexStore;
        CheckStore(storePos, assignment.Value, valueType, assignmentTargetType,
            assignment, assignment.Span);
    }

    /// <summary>
    /// <c>x ??= v</c> is a store into the LEFT slot, decided by the store seam at
    /// <see cref="StorePosition.CoalesceAssign"/> for EVERY target kind — local, member, index,
    /// narrowed local (plan-757fbb Decision 6, #1767). The one route for all of them: the
    /// identifier-only arm this replaces reused <c>StorePosition.Augmented</c>, classified without
    /// applying (the float32 literal stayed a <c>double</c>, the conditional's branches carried no
    /// cast — CS0266/CS1503 behind SPY0908), let a non-nullable left through to CS0019, and left
    /// member and index targets on the operator path that refused every payload form.
    ///
    /// <para>The target is typed by its DECLARATION. The operator reads the whole slot
    /// (<c>x.IsSome ? x : …</c> / <c>x ?? …</c>), so a read narrowing on the target must not apply —
    /// a narrowed <c>x</c> reads <c>x.Unwrap()</c>, which has no <c>IsSome</c> (CS1061) — and
    /// <c>??=</c> on a non-None name is a no-op whose <c>RemoveNone</c> fact survives (Decision 4,
    /// <c>NarrowingFlowAnalysis.Kill</c>). <c>_plainStoreTarget</c> gives member and index targets
    /// the declared slot; <c>_typeTestOperand</c> is what <c>CheckIdentifier</c> honours for the
    /// same raw read.</para>
    ///
    /// <para>Order of decisions. (a) A non-nullable, non-Optional left is refused SPY0222 BEFORE
    /// the value is checked (spec: "y is not nullable or optional"): the refusal is about the
    /// left, and checking a <c>Some(v)</c> RHS against a non-Optional expectation cascades a wrong
    /// SPY0230. (b) A bare <c>None</c> RHS keeps its SPY0222 — assigning absence to an absent slot
    /// is a no-op and likely a mistake; <c>None()</c> is typed by the slot like any RHS (SPY0244 at
    /// a <c>T | None</c> slot from the constructor itself, a running no-op at a <c>T?</c> slot).
    /// (c) The seam: whole slot first (<c>T?</c> into <c>T?</c>, <c>T | None</c> into
    /// <c>T | None</c>), then the payload — the constant, float32, decimal, LiteralString and
    /// conditional arms record the SAME node-keyed facts a plain store records, the cross-family
    /// cells refuse with the <c>maybe</c>/unwrap steers, and an Optional slot taking a payload
    /// records the wrap fact <c>GenerateNullCoalesceValue</c> prints as <c>Optional&lt;T&gt;.Some(…)</c>.</para>
    /// </summary>
    private void CheckNullCoalesceAssignment(Assignment assignment)
    {
        SemanticType targetType;
        using (ScopedValue.Push(ref _indexStoreTarget, IndexStoreTarget.Of(assignment)))
        using (ScopedValue.Push(ref _plainStoreTarget, assignment.Target))
        using (ScopedValue.Push(ref _typeTestOperand, assignment.Target))
            targetType = CheckExpression(assignment.Target);

        if (assignment.Target is Identifier targetId)
        {
            // The slot and its mutability are the written binding's: under a declaration the declared
            // one (plan-4f7aad D2), never a nearer binding of the spelling (#2424 c4).
            var symbol = StoreValidationBinding(targetId.Name);
            if (symbol is VariableSymbol { IsConstant: true })
            {
                AddError($"Cannot use augmented assignment on constant variable '{targetId.Name}'",
                    assignment.LineStart, assignment.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                    span: assignment.Span);
                return;
            }

            // The whole slot is the ROOT binding's declared type, not a payload-typed rebinding
            // version's (R-T): after `x = 5` inside `if x is not None:`, `x ??= 7` still stores
            // into the `int?` slot.
            if (symbol is VariableSymbol variable)
                targetType = DeclaredBindingType(variable);
        }

        if (targetType is UnknownType)
        {
            // Error recovery: the target was already refused; still type the RHS for its own sake.
            CheckExpression(assignment.Value);
            return;
        }

        // (a) The left must be able to hold absence.
        if (targetType is not (OptionalType or NullableType))
        {
            var slot = targetType.GetDisplayName();
            AddError(
                $"Type '{slot}' does not support operator '??=': the target must be nullable "
                + $"('{slot} | None') or Optional ('{slot}?')",
                assignment.LineStart, assignment.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidBinaryOperation,
                span: assignment.Span);
            return;
        }

        SemanticType valueType;
        using (EnterStore(StorePosition.CoalesceAssign, targetType, assignment.Value))
            valueType = CheckExpression(assignment.Value);

        if (valueType is UnknownType)
            return;

        // (b) Bare None keeps its operator refusal.
        if (valueType is VoidType)
        {
            ReportUnsupportedBinaryOperator(assignment, "??=", targetType, valueType);
            return;
        }

        // (c) The seam decides the RHS against the whole slot, payload second (StoreSlotType).
        if (!CheckStore(StorePosition.CoalesceAssign, assignment.Value, valueType, targetType,
                assignment, assignment.Span))
            return;

        if (targetType is OptionalType)
        {
            // C#'s `??` does not apply to Optional<T>: the emitter prints x.IsSome ? x : value.
            // A payload RHS wraps (`x ??= 42` → Optional<int>.Some(42)); an Optional RHS
            // (`x ??= Some(42)`, `x ??= o`) is the whole slot and does not — the lowering pass
            // derives the wrap from the value's recorded type (IrOptionalStoreWrap, P82 #2443).
            _semanticInfo.SetOperatorLowering(assignment,
                new OperatorLowering(OperatorLoweringKind.OptionalCoalesceBothOptional));
        }
    }

    /// <summary>
    /// The binary operator an augmented assignment desugars to, or null for the forms that have no
    /// binary twin. Lets the augmented site reuse the binary site's constant pre-step
    /// (<c>EffectiveOperandTypes</c>) so `u64 += 1` and `u32 += 1` decide a constant operand the
    /// way `u64 + 1` does (plan-299c1b Decision 3).
    /// </summary>
    private static BinaryOperator? AugmentedBinaryOperator(AssignmentOperator op) => op switch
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
        _ => null,
    };

    /// <summary>
    /// Validates the RHS of a classified collection-mutation augmented assignment against the
    /// mutator's Python contract (#1682). Returns <c>true</c> when the RHS is accepted;
    /// reports SPY0222 and returns <c>false</c> when it is not.
    /// </summary>
    private bool ValidateCollectionMutationRhs(
        AugmentedCollectionAssignment.AugmentedMutation classified,
        Assignment assignment,
        SemanticType targetType,
        SemanticType valueType)
    {
        var gt = (GenericType)targetType;
        if (gt.TypeArguments.Count == 0)
            return true;

        switch (classified.RhsShape)
        {
            case AugmentedCollectionAssignment.RhsShapeKind.IterableOfElement:
                {
                    var targetElement = gt.TypeArguments[0];
                    var rhsElement = _typeInference.InferIterableElementType(valueType);
                    if (rhsElement == null)
                    {
                        ReportUnsupportedBinaryOperator(assignment,
                            GetAssignmentOperatorSymbol(assignment.Operator), targetType, valueType,
                            messageSuffix: $" — '{classified.PythonName}' requires an iterable");
                        return false;
                    }
                    // Variance-convertible, not merely assignable. `Extend` takes a covariant
                    // `IEnumerable<T>`, so a Dog element reaches an Animal list (a reference
                    // conversion, and it still runs) while an int8 element does NOT reach an int list —
                    // .NET declares no variance over value types, and accepting it on assignability is
                    // what sent `xs: list[int]; xs += list[int8]` to Roslyn as CS1503 behind SPY0908.
                    // This is #1682's `dict |=` rule at the sibling arm, through the one predicate.
                    if (!IsVarianceConvertible(rhsElement, targetElement))
                    {
                        AddError(
                            $"Element type '{rhsElement.GetDisplayName()}' of the iterable is not assignable to "
                            + $"'{targetElement.GetDisplayName()}'"
                            + " — the mutator binds a covariant IEnumerable, so the element types must"
                            + " match or be related by inheritance; build a new list instead",
                            assignment.LineStart, assignment.ColumnStart,
                            code: DiagnosticCodes.Semantic.InvalidBinaryOperation,
                            span: assignment.Span);
                        return false;
                    }
                    if (ClassifyIterableSource(
                            assignment.Value, valueType, targetElement,
                            StorePosition.Augmented, "iterable operand")
                        is { } projection)
                        _semanticInfo.SetIterableProjection(assignment.Value, projection);
                    return true;
                }

            case AugmentedCollectionAssignment.RhsShapeKind.ExactInt:
                {
                    // `xs *= n` lowers to InPlaceRepeat(int), so the count is anything a C# `int`
                    // parameter admits — an int8 count is an implicit widening, not a different shape.
                    // Requiring the type to BE `int` refused `n: int8; xs *= n`, which ran before the
                    // shape rule existed (#1682).
                    if (!IsAssignable(valueType, SemanticType.Int))
                    {
                        ReportUnsupportedBinaryOperator(assignment,
                            GetAssignmentOperatorSymbol(assignment.Operator), targetType, valueType,
                            messageSuffix: " — list repetition requires an int count");
                        return false;
                    }
                    return true;
                }

            case AugmentedCollectionAssignment.RhsShapeKind.SetLike:
                {
                    if (valueType is not GenericType { Name: "set" or "frozenset" })
                    {
                        ReportUnsupportedBinaryOperator(assignment,
                            GetAssignmentOperatorSymbol(assignment.Operator), targetType, valueType,
                            messageSuffix: $" — use s.{classified.PythonName}(xs) to update from any iterable");
                        return false;
                    }
                    var targetElement = gt.TypeArguments[0];
                    var rhsGt = (GenericType)valueType;
                    // Same predicate as the list arm: the set mutators bind covariant sequence
                    // interfaces, which .NET does not extend over value types (#1682's rule).
                    if (rhsGt.TypeArguments.Count > 0
                        && !IsVarianceConvertible(rhsGt.TypeArguments[0], targetElement))
                    {
                        AddError(
                            $"Element type '{rhsGt.TypeArguments[0].GetDisplayName()}' is not assignable to "
                            + $"set element type '{targetElement.GetDisplayName()}'",
                            assignment.LineStart, assignment.ColumnStart,
                            code: DiagnosticCodes.Semantic.InvalidBinaryOperation,
                            span: assignment.Span);
                        return false;
                    }
                    return true;
                }

            case AugmentedCollectionAssignment.RhsShapeKind.MappingOrPairs:
                {
                    var targetK = gt.TypeArguments[0];
                    var targetV = gt.TypeArguments.Count > 1 ? gt.TypeArguments[1] : SemanticType.Unknown;

                    if (valueType is GenericType { Name: "dict" } dictRhs && dictRhs.TypeArguments.Count >= 2)
                    {
                        // EXACT type arguments, not assignable ones. `d |= e` lowers to
                        // `Dict.Update(IReadOnlyDictionary<K, V>)`, and that interface is INVARIANT in
                        // both parameters, so a `dict[str, Derived]` cannot bind to a
                        // `dict[str, Base]`'s mutator however assignable the elements are. Accepting it
                        // on element assignability is what produced CS1503 behind SPY0908 (#1682); the
                        // refusal names invariance instead. `d.update(e)` is NOT the steer — it takes
                        // the same invariant interface and is SPY0354 (measured), so the advice is a
                        // per-item loop or an explicit copy.
                        if (!dictRhs.TypeArguments[0].Equals(targetK)
                            || !dictRhs.TypeArguments[1].Equals(targetV))
                        {
                            AddError(
                                $"dict[{dictRhs.TypeArguments[0].GetDisplayName()}, {dictRhs.TypeArguments[1].GetDisplayName()}] "
                                + $"is not assignable to dict[{targetK.GetDisplayName()}, {targetV.GetDisplayName()}]"
                                + " — the merge binds an invariant IReadOnlyDictionary, so the key and"
                                + " value types must match exactly; copy the entries in a loop instead",
                                assignment.LineStart, assignment.ColumnStart,
                                code: DiagnosticCodes.Semantic.InvalidBinaryOperation,
                                span: assignment.Span);
                            return false;
                        }
                        return true;
                    }

                    var elemType = _typeInference.InferIterableElementType(valueType);
                    if (elemType is TupleType { ElementTypes.Count: 2 } pair)
                    {
                        if (!IsAssignable(pair.ElementTypes[0], targetK)
                            || !IsAssignable(pair.ElementTypes[1], targetV))
                        {
                            AddError(
                                $"Pair type ({pair.ElementTypes[0].GetDisplayName()}, {pair.ElementTypes[1].GetDisplayName()}) "
                                + $"is not assignable to ({targetK.GetDisplayName()}, {targetV.GetDisplayName()})",
                                assignment.LineStart, assignment.ColumnStart,
                                code: DiagnosticCodes.Semantic.InvalidBinaryOperation,
                                span: assignment.Span);
                            return false;
                        }
                        if (ClassifyIterableSource(
                                assignment.Value, valueType, null,
                                StorePosition.Augmented, "iterable operand")
                            is { } projection)
                            _semanticInfo.SetIterableProjection(assignment.Value, projection);
                        return true;
                    }

                    ReportUnsupportedBinaryOperator(assignment,
                        GetAssignmentOperatorSymbol(assignment.Operator), targetType, valueType,
                        messageSuffix: " — dict |= requires a dict or an iterable of (key, value) pairs");
                    return false;
                }

            default:
                return false;
        }
    }

    /// <summary>
    /// Refuses a lambda bound to a name when inference could not fill in its unannotated parameter
    /// types and the binding supplied no expected type to take them from (#1212). Returns the type
    /// to bind: <paramref name="inferred"/> when the binding is fine, or
    /// <see cref="SemanticType.Unknown"/> after reporting, so downstream reads of the target do not
    /// cascade secondary errors.
    ///
    /// <para>Without this the emitter falls back to <c>var</c> — the recorded
    /// <see cref="FunctionType"/> is unusable because it contains <see cref="UnknownType"/> — and
    /// C# rejects the result with CS8917 ("the delegate type could not be inferred") behind
    /// SPY0908. Per #1146 an accepted shape must either compile or be refused at semantic time;
    /// there is no principled type to infer here (<c>len(s)</c> admits every sized type), so this
    /// refuses and names the remedy.</para>
    ///
    /// <para>Its reach is deliberately narrow. Both binding seams set <c>_expectedType</c> from the
    /// target before checking the value, so every binding that <em>can</em> type the lambda already
    /// does; <c>TryInferLambdaParamTypesFromBody</c> has already resolved the body shapes it can
    /// (<c>lambda x: x * 2</c>, <c>lambda x: f(x)</c>); a parameter the user annotated is excluded
    /// even when the annotation failed to resolve, since that error is already reported; a
    /// return-type-only unresolution is not this diagnostic, so an erroring body is left to report
    /// itself; and lambdas in argument position never reach here at all.</para>
    /// </summary>
    private SemanticType CheckLambdaBindingInferable(Expression? value, SemanticType inferred)
    {
        if (value == null
            || UnwrapParenthesized(value) is not LambdaExpression lambda
            || inferred is not FunctionType functionType)
        {
            return inferred;
        }

        var unresolved = new List<Parameter>();
        for (int i = 0; i < lambda.Parameters.Length && i < functionType.ParameterTypes.Count; i++)
        {
            if (lambda.Parameters[i].Type == null && functionType.ParameterTypes[i] is UnknownType)
                unresolved.Add(lambda.Parameters[i]);
        }

        if (unresolved.Count == 0)
            return inferred;

        // A parameter the body could not type because the body reads a name whose `global` / `nonlocal` declaration
        // was refused (plan-4f7aad T9): that refusal is the one diagnostic, and the parameter is its consequence.
        if (ReadsRefusedN6Name(lambda.Body))
        {
            MarkExpressionAsErrorRecovery(lambda,
                ErrorRecoveryReason.AlreadyReported("its body reads a name whose 'global' / 'nonlocal' declaration was refused (SPY0623)"));
            return SemanticType.Unknown;
        }

        // Operator sections and partial application lower to a lambda whose parameters the user
        // never wrote and cannot annotate, so the remedy has to be a different one.
        bool isSynthesized = unresolved.Any(p =>
            p.Name.StartsWith(SynthesizedPlaceholderPrefix, StringComparison.Ordinal));

        var message = isSynthesized
            ? "Cannot infer the parameter types of this operator section. Annotate the target with a "
              + "function type (for example 'f: (int, int) -> int = (_ + _)'), or write a lambda "
              + "with annotated parameters instead."
            : $"Cannot infer {DescribeUnresolvedParameters(unresolved)} of this lambda. Annotate "
              + $"{(unresolved.Count == 1 ? "it" : "them")} (for example 'lambda "
              + $"{unresolved[0].Name}: str: ...'), or annotate the target with a function type.";

        AddError(message, lambda.LineStart, lambda.ColumnStart,
            code: DiagnosticCodes.Semantic.UnresolvedLambdaParameterType,
            span: lambda.Span);

        return SemanticType.Unknown;
    }

    /// <summary>Prefix the parser gives operator-section and partial-application parameters.</summary>
    private const string SynthesizedPlaceholderPrefix = "__placeholder_";

    private static string DescribeUnresolvedParameters(List<Parameter> unresolved)
    {
        var names = string.Join(", ", unresolved.Select(p => $"'{p.Name}'"));
        return unresolved.Count == 1
            ? $"the type of parameter {names}"
            : $"the types of parameters {names}";
    }

    /// <summary>
    /// What a statement store of a name binds against — the result of
    /// <see cref="StatementStorePredecessor"/>.
    /// </summary>
    /// <param name="Predecessor">The binding the store writes through to (chains to), or null when
    /// the store declares a fresh binding.</param>
    /// <param name="RefusedConstant">The <c>const</c> the store would reach, when it is refused
    /// (SPY0225); <paramref name="Predecessor"/> is then null.</param>
    private readonly record struct StatementStoreBinding(VariableSymbol? Predecessor, VariableSymbol? RefusedConstant);

    /// <summary>
    /// The ONE introduce-vs-write-through decision for a statement store of <paramref name="name"/>
    /// (#1974). Every statement binder asks here instead of spelling the lookup itself: the
    /// identifier arm of <see cref="CheckAssignment"/>, the tuple-element binder of
    /// <see cref="CheckTupleUnpackingElements"/>, the star path's
    /// <see cref="BindAssignmentUnpackingIdentifier"/> and its value-slot lookup in
    /// <see cref="CheckStarValueElements"/>.
    /// <list type="bullet">
    ///   <item>A write-through store (<paramref name="introduces"/> false — bare <c>x = e</c>,
    ///     <c>a, b = e</c>, <c>first, *rest = e</c>) chains to the nearest existing variable of the
    ///     name in ANY enclosing scope (same scope, enclosing block, enclosing function, module), and
    ///     is refused when that variable is a <c>const</c>.</item>
    ///   <item>An introducing store (<paramref name="introduces"/> true — every <c>let</c> form) has
    ///     no predecessor: it is a fresh binding even over an existing name, which the local-name
    ///     allocator versions. It is refused only by a <c>const</c> of the name in the SAME scope (a
    ///     redefinition, as <c>x: T = e</c> is); an outer <c>const</c> is shadowed.</item>
    /// </list>
    /// Stage 2 of #1974 turns a write-through store with no predecessor into a refusal HERE, so the
    /// flip is one arm, not one per binder. N6 (plan-074752 D3) narrows "any enclosing scope" to the
    /// store's own function, or the binding its <c>global</c> / <c>nonlocal</c> declaration names;
    /// the seam (<see cref="TryRefuseStore"/>) refuses the rest before a binder asks here.
    /// </summary>
    private StatementStoreBinding StatementStorePredecessor(string name, bool introduces)
    {
        if (introduces)
        {
            return _symbolTable.Lookup(name, searchParents: false) is VariableSymbol { IsConstant: true } sameScopeConstant
                ? new StatementStoreBinding(null, sameScopeConstant)
                : new StatementStoreBinding(null, null);
        }

        // N6 (plan-074752 D2, D3): a declared name's predecessor is the binding its declaration names, never
        // a nearer one. An undeclared store reaches no other function's binding: the bare-store seam
        // (TryRefuseStore) has refused it, and a caller that only types a slot (CheckStarValueElements,
        // StarRestElementType) finds none there — except a const, whose SPY0225 the caller reports.
        var (reach, bound, declaration) = ClassifyStoreReach(name);
        var reached = reach switch
        {
            StoreReach.Declared => declaration!.Target,
            StoreReach.CrossesToModule or StoreReach.CrossesToEnclosingFunction =>
                bound is VariableSymbol { IsConstant: true } ? bound : null,
            _ => _symbolTable.Lookup(name, searchParents: true),
        } as VariableSymbol;
        return reached is { IsConstant: true }
            ? new StatementStoreBinding(null, reached)
            : new StatementStoreBinding(reached, null);
    }

    /// <summary>
    /// Reports SPY0225 for a statement store <see cref="StatementStorePredecessor"/> refused: a
    /// redefinition for an introducing store, a reassignment for a write-through one.
    /// </summary>
    private void ReportStatementStoreToConstant(
        string name, bool introduces, string reassignSuffix, int line, int column, Text.TextSpan? span)
    {
        AddError(introduces
                ? $"Cannot redefine constant variable '{name}'"
                : $"Cannot reassign constant variable '{name}'{reassignSuffix}",
            line, column, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget, span: span);
    }

    private void CheckVariableDeclaration(VariableDeclaration varDecl)
    {
        // `let x: T = e` (IsLet, #1974) takes exactly this path: a VariableDeclaration always
        // declares a fresh binding, is refused by a same-scope const (SPY0225 below) and shadows an
        // outer one — the same law StatementStorePredecessor gives the unannotated `let`.
        // A type body's const fields go into scope BEFORE any initializer is checked, so the body
        // resolves its own const dependency order exactly as C# does. Two defects came from their
        // absence. The declaration below found nothing in scope and built a SECOND VariableSymbol
        // for a const NameResolver had already put in the type's Fields — every reference bound to
        // that second symbol while code generation named the first, so a bare read in a signature
        // position had no CodeGenInfo and the emitter threw SPY0909 (#1791). And the body was read
        // strictly top to bottom, so `const A: int = B` above `const B: int = 3` reported SPY0200
        // for a name the class plainly declares (#1795).
        DefineTypeBodyConstFields();

        var declaredType = _typeResolver.ResolveTypeAnnotation(varDecl.Type, AnnotationPosition.Value);

        // An annotation that failed to resolve was already reported (#2075): the slot is annotated,
        // so neither its initializer (as uninferable) nor its absence (as an initializer-less `auto`)
        // may be diagnosed a second time.
        var annotationErrored = varDecl.Type != null && _semanticInfo.IsAnnotationErrorRecovery(varDecl.Type);
        using var annotationRecovery = ScopedValue.Push(ref _inErrorRecoveredAnnotationSlot,
            _inErrorRecoveredAnnotationSlot || annotationErrored);

        if (varDecl.InitialValue != null)
        {
            // A class field, @static field or module-variable initializer is checked directly in
            // its declaring TypeBody/Module scope, which owns no LocalBindingLedger — a
            // comprehension, generator, lambda or walrus inside the initializer had no scope to
            // claim its locals, and the emitter crashed with SPY0909 (#1685). Push a scope only
            // when we aren't already inside a ledger-owning one (an ordinary local's own
            // initializer, however many blocks deep in a function body, already has an owning
            // ledger from that function and needs no extra scope). The pushed scope classifies as
            // ScopeKind.InitializerHost, NOT FunctionLike — it must stay transparent to R-Y so a
            // sibling class-body/module const initializer can still reference another by bare name
            // (see SymbolTable.ClassifyScope "initializer:" remarks).
            bool pushedInitializerScope = !_symbolTable.IsInsideLedgerOwningScope;
            if (pushedInitializerScope)
                _symbolTable.EnterScope($"initializer:{varDecl.Name}");

            // A type-body field's or const's initializer names its declaration, so a bare sibling
            // read inside it resolves by the C# position the initializer is emitted in (P21h D8,
            // TypeChecker.ClassScopeRule).
            var initializerOwner = pushedInitializerScope && _currentClass != null
                ? FieldInitializerReader(varDecl, _currentClass)
                : _initializerOwner;

            SemanticType initType;
            using (ScopedValue.Push(ref _initializerOwner, initializerOwner))
            using (EnterStore(StorePosition.Declaration, declaredType, varDecl.InitialValue))
                initType = CheckExpression(varDecl.InitialValue);

            if (pushedInitializerScope)
                _symbolTable.ExitScope();

            if (declaredType is UnknownType)
                initType = CheckLambdaBindingInferable(varDecl.InitialValue, initType);

            if (declaredType is UnknownType && initType is VoidType)
            {
                var resolved = BestCommonType(
                    new[] { ((Expression?)varDecl.InitialValue, initType) },
                    null, StorePosition.Declaration, varDecl,
                    $"'{varDecl.Name}'",
                    new BestCommonTypeOptions(
                        AnnotateSteer: $"'{varDecl.Name}: T = ...'",
                        NoneAnnotateSteer: BindingNoneSteer(varDecl.Name)));
                initType = resolved;
            }

            if (declaredType is UnknownType)
            {
                declaredType = NativeCollectionForm(initType);
                if (varDecl.Type != null)
                {
                    _semanticInfo.SetTypeAnnotation(varDecl.Type, declaredType, boundSymbol: null); // inferred
                }
            }
            else
            {
                CheckStore(StorePosition.Declaration, varDecl.InitialValue, initType, declaredType,
                    varDecl, varDecl.Span);
            }

            if (initType is FunctionType { OptionalParameterCount: > 0 } sourceFt
                && declaredType is FunctionType targetFt
                && targetFt.OptionalParameterCount < sourceFt.OptionalParameterCount)
            {
                _diagnostics.AddWarning(
                    "Default parameters are erased when converting to a function type — " +
                    "callers through this value must provide all arguments",
                    varDecl.Span,
                    varDecl.LineStart, varDecl.ColumnStart,
                    _currentFilePath,
                    DiagnosticCodes.Validation.DefaultsErasedByConversion,
                    CompilerPhase.TypeChecking);
            }
        }
        else if (declaredType is UnknownType && !annotationErrored)
        {
            AddError($"Variable '{varDecl.Name}' declared with 'auto' must have an initializer",
                varDecl.LineStart, varDecl.ColumnStart, code: DiagnosticCodes.Semantic.InvalidAutoVariable,
                span: varDecl.Span);
        }
        else if (!annotationErrored)
        {
            // R-QI (plan-777361 D7): module or @static storage with no initializer is SPY0620.
            RefuseStorageWithoutInitializer(varDecl, declaredType);
        }

        // Check if symbol already exists in current scope
        var existingSymbol = _symbolTable.Lookup(varDecl.Name, searchParents: false);

        // A declaration NameResolver owns had its collision verdict there, ONE owner (P21g, #2360):
        // a type-body field or const (the member seam, TryDeclareMember) and a module const
        // (ResolveConstantDeclaration). A holder that is not the declaration's OWN symbol — a nested
        // type, alias, type parameter, function, an earlier field or const, a module property —
        // means it was REFUSED there. Reporting it again here drew SPY0204 twice under Analyze (24
        // member pairs; for a field before a same-named alias, the second at the EARLIER line,
        // because the type body's aliases are registered before its fields are checked; a module
        // const after a module property once the property arm below refuses), and SPY0225 beside
        // SPY0204 for a field over a const. Decline silently and bind nothing: the first meaning
        // stays in force (D10).
        if (existingSymbol != null && IsNameResolverOwnedDeclaration(varDecl)
            && !existingSymbol.IsDeclaredAt(varDecl))
            return;

        // A module variable is NameResolver's symbol (plan-777361 D1): the checker completes it and
        // creates none, so an importer's export and a body above the declaration read this object.
        var declaresModuleVariable = IsModuleVariableDeclaration(varDecl);
        // The file is part of the identity: an imported variable declared at the same span of
        // another file is not this declaration's symbol (DeclaredModuleVariable).
        if (declaresModuleVariable && DeclaredModuleVariable(varDecl) is { } declaredVariable)
        {
            CompleteDeclaredVariable(varDecl, declaredVariable, declaredType);
            return;
        }

        // A hoisted def/class with this name makes the declaration a duplicate definition —
        // Scope.Define would throw on the collision.
        if (TryReportNonVariableRedefinition(varDecl.Name, varDecl.LineStart, varDecl.ColumnStart, varDecl.Span,
                declares: true))
            return;

        // For constants:
        // - Module-level consts are already created by NameResolver, so we update their type
        // - A class/struct FIELD const is created by NameResolver too, in the TYPE's Fields, and
        //   DefineTypeBodyConstFields put that object in scope, so it takes the same arm
        // - Function-level consts are NOT created by NameResolver, so we need to create them
        if (varDecl.IsConst)
        {
            if (existingSymbol is VariableSymbol existingConst)
            {
                // Already created by NameResolver — a module const, or a field const the type body
                // put in scope. Update its type now that we've resolved it, on BOTH channels: this
                // symbol is what an importing file reads through ModuleSymbol.Exports, and it reads
                // the SYMBOL, not this file's binding (#1674 export-kind totality — see
                // RecordDeclaredConstType).
                RecordDeclaredConstType(existingConst, declaredType);
                _semanticInfo.SetDeclarationSymbol(varDecl, existingConst);
                TryFoldConstantValue(existingConst, declaredType, varDecl.InitialValue);
                return;
            }

            // Function-level const - we need to create it
            var constSymbol = new VariableSymbol
            {
                Name = varDecl.Name,
                Kind = SymbolKind.Variable,
                Type = declaredType,
                IsConstant = true,
                IsNameBacktickEscaped = varDecl.IsNameBacktickEscaped,
                DeclarationLine = varDecl.LineStart,
                DeclarationColumn = varDecl.ColumnStart,
                NameDeclarationLine = varDecl.NameLineStart,
                NameDeclarationColumn = varDecl.NameColumnStart,
                NameDeclarationColumnEnd = varDecl.NameColumnEnd,
                DeclarationSpan = varDecl.Span,
                DeclaringFilePath = _currentFilePath
            };
            _symbolTable.Define(constSymbol);
            SemanticBinding.SetVariableType(constSymbol, declaredType);
            _semanticInfo.SetDeclarationSymbol(varDecl, constSymbol);
            _semanticInfo.SetTargetBinding(varDecl, new TargetBinding(TargetBindingKind.Declares));
            TryFoldConstantValue(constSymbol, declaredType, varDecl.InitialValue);
            return;
        }

        if (existingSymbol is VariableSymbol existingVar)
        {
            // In Sharpy, variables can be redefined in the same scope (Python-like behavior)
            // However, constants cannot be redefined
            if (existingVar.IsConstant)
            {
                AddError($"Cannot redefine constant variable '{varDecl.Name}'",
                    varDecl.LineStart, varDecl.ColumnStart, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget,
                    span: varDecl.Span);
                return;
            }

            // For non-const variables, allow redefinition with new type
            // This enables Python-like behavior where variables can be reassigned to different types
            // The Scope.Define will replace the existing symbol
        }

        // #2125: a second module-level declaration keeps its own checker symbol (today's verdict);
        // NameResolver's first symbol is the export. It is the one module variable the checker still
        // creates (plan-777361 D1, P21b), until #2125 rules the redeclaration.
        var newSymbol = new VariableSymbol
        {
            Name = varDecl.Name,
            Kind = SymbolKind.Variable,
            Type = declaredType,
            IsConstant = false,
            IsNameBacktickEscaped = varDecl.IsNameBacktickEscaped,
            DeclarationLine = varDecl.LineStart,
            DeclarationColumn = varDecl.ColumnStart,
            NameDeclarationLine = varDecl.NameLineStart,
            NameDeclarationColumn = varDecl.NameColumnStart,
            NameDeclarationColumnEnd = varDecl.NameColumnEnd,
            DeclarationSpan = varDecl.Span,
            DeclaringFilePath = _currentFilePath
        };
        _symbolTable.Define(newSymbol);
        if (varDecl.IsLet)
            RecordLetBinding(newSymbol);
        CompleteDeclaredVariable(varDecl, newSymbol, declaredType);
    }

    /// <summary>
    /// Writes a variable declaration's checked facts onto its symbol: the type, the declaration
    /// binding and the list backing. The symbol is the checker's own for a local, and NameResolver's
    /// for a module variable (plan-777361 D1), which the checker completes and never replaces.
    /// </summary>
    private void CompleteDeclaredVariable(VariableDeclaration varDecl, VariableSymbol symbol, SemanticType declaredType)
    {
        symbol.Type = declaredType;
        SemanticBinding.SetVariableType(symbol, declaredType);
        _semanticInfo.SetDeclarationSymbol(varDecl, symbol);
        _semanticInfo.SetTargetBinding(varDecl, new TargetBinding(TargetBindingKind.Declares));

        // A local declared with an explicit list[T] annotation emits as a concrete Sharpy.List<T>
        // (the annotation forces that C# type), so it is eligible for the non-negative index fast
        // path (#1052). Inferred locals go through `var` and may bind a CLR array, so they default
        // to Unknown (not recorded here).
        if (varDecl.Type != null && declaredType is GenericType { Name: BuiltinNames.List })
            _listBackingKinds[symbol] = ListBackingKind.SharpyList;
    }

    /// <summary>
    /// The module variable of this module that a bare <paramref name="name"/> in a function-like scope binds, when it is
    /// declared BELOW (<paramref name="line"/>, <paramref name="column"/>) — and so below the function: a plain, non-
    /// imported module variable of this file. Null otherwise, and outside a function. The one "declared below this
    /// function" predicate of the interim read refusal (review F2, a read past a block; #2425).
    /// </summary>
    private VariableSymbol? ModuleVariableDeclaredBelow(string name, int line, int column)
    {
        if (_currentFunctionReturnType == null)
            return null;

        // The module's own variable of the name, by the cheap facts first: the scope walk that decides whether the
        // name binds it runs last.
        var module = _declarationModuleScope ?? CurrentModuleScope();
        if (module?.Lookup(name, searchParent: false) is not VariableSymbol { IsConstant: false, IsModuleProperty: false } variable
            || !string.Equals(variable.DeclaringFilePath, _currentFilePath, StringComparison.Ordinal)
            || variable.DeclarationLine is not int declarationLine
            || module.LookupImportBinding(name) != null)
            return null;

        if (declarationLine < line || (declarationLine == line && (variable.DeclarationColumn ?? 0) <= column))
            return null;

        return ReferenceEquals(_symbolTable.Lookup(name), variable) ? variable : null;
    }

    /// <summary>
    /// A bare read in a function body that binds a module variable declared BELOW the function
    /// (<see cref="ModuleVariableDeclaredBelow"/>), where the reading function or an enclosing one binds the same name
    /// in a block-scoped position ANYWHERE in its body (<see cref="FunctionBlockBindings"/>: a <c>for</c> target, an
    /// <c>if</c>/<c>while</c>/<c>try</c>/<c>with</c>/<c>match</c>/<c>defer</c> block's declaration, a capture, an
    /// <c>except</c>/<c>with</c> name), before the read or after it, or declares it at its own top level after the read
    /// (a declaration or a nested <c>def</c>; an enclosing body's, for a nested body's read): SPY0200, interim until N5
    /// rules these reads (#2425; P78 review F2 and F2b, lead ruling). Python's rule is function-wide — such a name is the function's
    /// local throughout it and its closures — so python reads (or fails to read) that local where Sharpy's read would
    /// bind the module variable. At the dev merge-base cd2d9cd40 the read was SPY0200 because the later module
    /// variable was invisible to the function; plan-777361 D1 made it visible. The message names the first such
    /// binding and says the module read is refused; it never calls the declared name undefined.
    /// <para>No such binding: a comprehension's variable (python's does not leak either, so python reads the module
    /// variable too), a nested def's own binding (python's enclosing function reads the module variable), a sibling
    /// function's. A module variable declared ABOVE the function is the same read at the other order and keeps
    /// today's verdict (it runs; #2425).</para>
    /// </summary>
    // TODO(#2425): interim — N5's S2 refusal replaces this (P78 review F2, lead ruling)
    private bool TryRefuseReadPastBlockOfLaterModuleVariable(Identifier id, Symbol symbol)
    {
        if (symbol is not VariableSymbol
            || _enclosingFunctionBodies.IsEmpty
            || !ReferenceEquals(ModuleVariableDeclaredBelow(id.Name, id.LineStart, id.ColumnStart), symbol))
            return false;

        string? blockKind = null;
        var blockLine = 0;
        var inReadingBody = true;
        foreach (var body in _enclosingFunctionBodies)
        {
            if (body.TryGetFirst(id.Name, out var kind, out var line))
            {
                (blockKind, blockLine) = (kind, line);
                break;
            }
            inReadingBody = false;
        }
        if (blockKind == null)
            return false;

        // A top-level declaration names no block: it is the function's own local, declared after this read (one
        // before it would have bound the read), or an enclosing function's.
        var binding = blockKind == FunctionBlockBindings.TopLevel
            ? $"'{id.Name}' is declared {(inReadingBody ? "later in this function" : "in an enclosing function")} at "
              + $"line {blockLine}, and Sharpy reads a local only after its declaration, while Python makes '{id.Name}' "
              + "a local of the whole function that declares it, its nested functions included"
            : $"'{id.Name}' declared inside the {blockKind} block at line {blockLine} is out of scope here — in "
              + "Sharpy, a block-scoped variable is visible only inside its block, after its declaration, while Python "
              + $"makes '{id.Name}' a local of the whole function that binds it, its nested functions included";
        AddError(
            binding + $" — and reading module variable '{id.Name}', declared below this function, in its place is "
            + "refused until such reads get their rule (N5, #2425); give the function's variable or the module variable "
            + "another name",
            id.LineStart, id.ColumnStart, code: DiagnosticCodes.Semantic.UndefinedVariable, span: id.Span);
        MarkExpressionAsErrorRecovery(id,
            ErrorRecoveryReason.AlreadyReported(
                "a read past a block-scoped variable of a module variable declared below the function (SPY0200, #2425)"));
        return true;
    }

    /// <summary>
    /// Pushes a function-like body (a def's, a property or event accessor's, an observer's) onto
    /// <see cref="_enclosingFunctionBodies"/> until the returned scope is disposed.
    /// </summary>
    private ScopedValue<ImmutableStack<FunctionBlockBindings>> EnterFunctionBody(ImmutableArray<Statement> body)
        => ScopedValue.Push(ref _enclosingFunctionBodies, _enclosingFunctionBodies.Push(new FunctionBlockBindings(body)));

    /// <summary>
    /// Whether <paramref name="varDecl"/> declares a module variable (plan-777361 D1): a non-const
    /// declaration directly in the module body, whose symbol NameResolver created.
    /// </summary>
    private bool IsModuleVariableDeclaration(VariableDeclaration varDecl)
        => !varDecl.IsConst && !AtNonDeclaringPosition
            && SymbolTable.ClassifyScope(_symbolTable.CurrentScope.Name) == SymbolTable.ScopeKind.Module;

    private void CheckReturn(ReturnStatement returnStmt)
    {
        if (_inExceptStarBlock)
        {
            AddError("'return' is not allowed inside 'except*' handler",
                returnStmt.LineStart, returnStmt.ColumnStart,
                code: DiagnosticCodes.Semantic.ReturnInExceptStar,
                span: returnStmt.Span);
            return;
        }

        if (_currentFunctionReturnType == null)
        {
            AddError("Return statement outside of function",
                returnStmt.LineStart, returnStmt.ColumnStart, code: DiagnosticCodes.Semantic.ReturnOutsideFunction,
                span: returnStmt.Span);
            return;
        }

        if (returnStmt.Value != null)
        {
            // A return slot is Unknown only when its annotation failed and was reported (an
            // unannotated function returns void), so, as for a declaration (#2075), the returned
            // value is not "uninferable" — `-> None?` with `return None()` reports SPY0614 alone.
            using var returnSlotRecovery = ScopedValue.Push(ref _inErrorRecoveredAnnotationSlot,
                _inErrorRecoveredAnnotationSlot || _currentFunctionReturnType is UnknownType);
            SemanticType returnType;
            using (EnterStore(StorePosition.Return, _currentFunctionReturnType!, returnStmt.Value))
                returnType = CheckExpression(returnStmt.Value);
            CheckStore(StorePosition.Return, returnStmt.Value, returnType, _currentFunctionReturnType!,
                returnStmt, returnStmt.Span);
            if (_currentFunctionReturnType is VoidType && returnType is VoidType)
            {
                var unwrapped = UnwrapParenthesized(returnStmt.Value);
                var kind = unwrapped is NoneLiteral
                    ? ReturnLoweringKind.ElideNoneOperand
                    : ReturnLoweringKind.EvaluateOperandThenReturn;
                _semanticInfo.SetReturnLowering(returnStmt, new ReturnLowering(kind));
            }
        }
        else if (_currentFunctionReturnType != SemanticType.Void && !_currentFunctionIsGenerator)
        {
            // Bare return in a generator is valid (becomes yield break in C#)
            AddError($"Function expects return type '{_currentFunctionReturnType.GetDisplayName()}' but got no return value",
                returnStmt.LineStart, returnStmt.ColumnStart, code: DiagnosticCodes.Semantic.MissingReturnValue,
                span: returnStmt.Span);
        }
    }

    private void CheckYield(YieldStatement yieldStmt)
    {
        // yield is only valid inside a function
        if (_currentFunctionReturnType == null)
        {
            AddError("'yield' cannot be used outside of a function",
                yieldStmt.LineStart, yieldStmt.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldOutsideFunction,
                span: yieldStmt.Span);
            return;
        }

        if (yieldStmt.IsFrom)
        {
            // yield from expr: the value must be iterable, element type must match
            var iterableType = CheckExpression(yieldStmt.Value);
            IterableArgumentProjection? yieldProjection = null;
            // The source question is asked of the protocol receiver view, so a loose
            // `tuple[...] | None` source is the same route as a bare tuple (#1792).
            if (ProtocolReceiverView(iterableType) is TupleType)
            {
                yieldProjection = ClassifyIterableSource(
                    yieldStmt.Value, iterableType, null, StorePosition.CollectionElement, "yield from source");
                if (yieldProjection != null)
                    _semanticInfo.SetIterableProjection(yieldStmt.Value, yieldProjection);
            }
            var elementType = yieldProjection?.ElementType
                ?? _typeInference.InferIterableElementType(iterableType);

            if (elementType == null && iterableType is not UnknownType)
            {
                AddError(
                    $"'yield from' requires an iterable, but got '{iterableType.GetDisplayName()}'",
                    yieldStmt.Value.LineStart, yieldStmt.Value.ColumnStart,
                    code: DiagnosticCodes.Semantic.TypeMismatch,
                    span: yieldStmt.Value.Span);
                return;
            }

            if (elementType != null && _currentFunctionReturnType != SemanticType.Void
                && _currentFunctionReturnType is not UnknownType)
            {
                // If there's a return type annotation, verify the element type matches
                if (!IsAssignable(elementType, _currentFunctionReturnType))
                {
                    AddError(
                        $"'yield from' element type '{elementType.GetDisplayName()}' is not assignable to declared return type '{_currentFunctionReturnType.GetDisplayName()}'"
                            + GeneratorReturnSteer(elementType, _currentFunctionReturnType),
                        yieldStmt.LineStart, yieldStmt.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeMismatch,
                        span: yieldStmt.Span);
                }
            }
        }
        else
        {
            SemanticType valueType;
            using (EnterStore(StorePosition.Yield, _currentFunctionReturnType!, yieldStmt.Value))
                valueType = CheckExpression(yieldStmt.Value);

            if (_currentFunctionReturnType != SemanticType.Void
                && _currentFunctionReturnType is not UnknownType)
            {
                CheckStore(StorePosition.Yield, yieldStmt.Value, valueType, _currentFunctionReturnType!,
                    yieldStmt, yieldStmt.Span);
            }
        }
    }

    private void CheckIf(IfStatement ifStmt)
    {
        // Resolve reads in the condition against the facts in effect at the branch point (#1042),
        // so a narrowed value from the enclosing flow is visible in a nested condition.
        _currentFacts = _narrowingFlow?.FactsBeforeBranch(ifStmt.Test) ?? _currentFacts;

        var (truthTestable, condType) = CheckTruthinessTest(ifStmt.Test);
        if (!truthTestable)
        {
            ReportNotTruthTestable(ifStmt.Test, condType, "If condition must be boolean");
        }

        // Check then branch. Narrowing inside the body is driven by the CFG facts each statement
        // resolves (#1042); only symbol scoping and control-flow depth are managed here.
        _symbolTable.EnterScope("if-then");
        _controlFlowDepth++;
        foreach (var stmt in ifStmt.ThenBody)
            CheckStatement(stmt);
        _controlFlowDepth--;
        _symbolTable.ExitScope();

        // Check elif clauses
        foreach (var elif in ifStmt.ElifClauses)
        {
            _currentFacts = _narrowingFlow?.FactsBeforeBranch(elif.Test) ?? _currentFacts;

            var (elifTruthTestable, elifCondType) = CheckTruthinessTest(elif.Test);
            if (!elifTruthTestable)
            {
                ReportNotTruthTestable(elif.Test, elifCondType, "Elif condition must be boolean");
            }

            _symbolTable.EnterScope("elif");
            _controlFlowDepth++;
            foreach (var stmt in elif.Body)
                CheckStatement(stmt);
            _controlFlowDepth--;
            _symbolTable.ExitScope();
        }

        // Check else branch (only if there are statements)
        if (ifStmt.ElseBody.Length > 0)
        {
            _symbolTable.EnterScope("if-else");
            _controlFlowDepth++;
            foreach (var stmt in ifStmt.ElseBody)
                CheckStatement(stmt);
            _controlFlowDepth--;
            _symbolTable.ExitScope();
        }

        // #817 (early-exit narrowing of statements following the if) is handled natively by the CFG
        // dataflow: when the then-branch exits, the else-edge facts flow to the post-if statements,
        // and read-site resolution materializes the accessor per node (#1081).
    }

    private void CheckWhile(WhileStatement whileStmt)
    {
        _currentFacts = _narrowingFlow?.FactsBeforeBranch(whileStmt.Test) ?? _currentFacts;

        var (whileTruthTestable, condType) = CheckTruthinessTest(whileStmt.Test);
        if (!whileTruthTestable)
        {
            ReportNotTruthTestable(whileStmt.Test, condType, "While condition must be boolean");
        }

        // Body narrowing is applied via CFG facts (#1042); read sites materialize the accessor (#1081).
        _symbolTable.EnterScope("while-body");
        _controlFlowDepth++;
        foreach (var stmt in whileStmt.Body)
            CheckStatement(stmt);
        _controlFlowDepth--;
        _symbolTable.ExitScope();

        // The else body runs once the condition is false without a break. It was never
        // type-checked (#1659): errors in it leaked to the C# compiler and its
        // expression statements carried no StatementLowering.
        if (whileStmt.ElseBody.Length > 0)
        {
            _symbolTable.EnterScope("while-else");
            foreach (var stmt in whileStmt.ElseBody)
                CheckStatement(stmt);
            _symbolTable.ExitScope();
        }
    }

    private void CheckFor(ForStatement forStmt)
    {
        if (forStmt.IsAsync && !_currentFunctionIsAsync)
        {
            AddError("'async for' can only be used inside 'async def' functions",
                forStmt.LineStart, forStmt.ColumnStart,
                code: DiagnosticCodes.Semantic.AwaitOutsideAsync, span: forStmt.Span);
        }

        // The iterator is the for-loop's branch condition in the CFG; resolve reads in it against the
        // facts at that point so an enclosing narrowing is visible (#1042).
        _currentFacts = _narrowingFlow?.FactsBeforeBranch(forStmt.Iterator) ?? _currentFacts;

        SemanticType iterType;
        using (ScopedValue.Push(ref _currentIterationSource, forStmt.Iterator))
            iterType = CheckExpression(forStmt.Iterator);

        // Enum type used as iterable: `for c in Color:` — CheckIdentifier returns Unknown
        // for TypeSymbol references, so resolve enum types explicitly here.
        if (iterType is UnknownType && forStmt.Iterator is Identifier enumId)
        {
            var sym = _symbolTable.Lookup(enumId.Name);
            if (sym is TypeSymbol { TypeKind: TypeKind.Enum } enumTypeSym)
            {
                iterType = new UserDefinedType { Name = enumTypeSym.Name, Symbol = enumTypeSym };
                _semanticInfo.SetExpressionType(forStmt.Iterator, iterType);
            }
        }

        var elementType = RecordIterationSourceFacts(forStmt.Iterator, iterType, "for iterator");

        // Enter scope for for-body block FIRST
        // This ensures loop variables are scoped to the loop
        _symbolTable.EnterScope("for-body");

        // Handle tuple unpacking: for x, y in items  or  for a, *rest in items — the one unpacking
        // rule owns the star, arity, list-source and nesting at every depth (#1846).
        if (forStmt.Target is TupleLiteral targetTuple)
        {
            CheckUnpackingTargets(targetTuple.Elements, elementType, UnpackingPosition.ForLoop,
                forStmt.LineStart, forStmt.ColumnStart, forStmt.Target.Span);

            _semanticInfo.SetExpressionType(forStmt.Target, elementType);
            if (elementType is UnknownType)
            {
                MarkExpressionAsErrorRecovery(forStmt.Target,
                    ErrorRecoveryReason.Propagated("the iterated sequence's element type"));
            }
        }
        // Add loop variable to scope
        // The target is typically an Identifier or TupleExpression
        Symbol? inductionVarToUnmark = null;
        if (forStmt.Target is Identifier id)
        {
            // Infer the type of the loop variable from the iterator
            var loopVarSymbol = new VariableSymbol
            {
                Name = id.Name,
                Kind = SymbolKind.Variable,
                Type = elementType,
                IsNameBacktickEscaped = id.IsNameBacktickEscaped,
                AccessLevel = AccessLevel.Public,
                DeclarationLine = id.LineStart,
                DeclarationColumn = id.ColumnStart,
                NameDeclarationLine = id.LineStart,
                NameDeclarationColumn = id.ColumnStart,
                DeclarationSpan = id.Span,
                DeclaringFilePath = _currentFilePath
            };

            _symbolTable.Define(loopVarSymbol);
            SemanticBinding.SetVariableType(loopVarSymbol, elementType);
            _semanticInfo.SetIdentifierSymbol(id, loopVarSymbol);
            _semanticInfo.SetTargetBinding(id, new TargetBinding(TargetBindingKind.Declares));

            if (RangeYieldsNonNegativeInts(forStmt.Iterator)
                && !IsNameReassignedIn(id.Name, forStmt.Body))
            {
                _nonNegativeInductionVars.Add(loopVarSymbol);
                inductionVarToUnmark = loopVarSymbol;
            }

            _semanticInfo.SetExpressionType(forStmt.Target, elementType);
            if (elementType is UnknownType)
            {
                MarkExpressionAsErrorRecovery(forStmt.Target,
                    ErrorRecoveryReason.Propagated("the iterated sequence's element type"));
            }
        }
        // A member or element target (`for H.t in xs:`, `for o.x in xs:`, `for xs[0] in ys:`) stores
        // through a resolved member: check it as the comprehension for-clause and the with-as target
        // do, so its resolution (MemberAccessResolution, ModuleMemberResolution) is recorded and the
        // emitter reads the target's storage fact instead of re-deriving it (plan-775c50, P77).
        else if (forStmt.Target is MemberAccess or IndexAccess)
        {
            CheckExpression(forStmt.Target);
            _semanticInfo.SetExpressionType(forStmt.Target, elementType);
        }

        // Check loop body statements
        _controlFlowDepth++;
        foreach (var stmt in forStmt.Body)
            CheckStatement(stmt);
        _controlFlowDepth--;

        if (inductionVarToUnmark != null)
            _nonNegativeInductionVars.Remove(inductionVarToUnmark);

        // Exit for-body scope
        _symbolTable.ExitScope();

        // The else body runs once the iterator is exhausted without a break. It was never
        // type-checked (#1659): errors in it leaked to the C# compiler and its
        // expression statements carried no StatementLowering.
        if (forStmt.ElseBody.Length > 0)
        {
            _symbolTable.EnterScope("for-else");
            foreach (var stmt in forStmt.ElseBody)
                CheckStatement(stmt);
            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// True when <paramref name="iterator"/> is a call to the builtin <c>range(...)</c> whose every
    /// yielded value is provably &gt;= 0 (#1052): <c>range(stop)</c> (values in <c>[0, stop)</c>);
    /// <c>range(start, stop)</c> or <c>range(start, stop, step)</c> where <c>start</c> is a
    /// non-negative int literal and (for the 3-arg form) <c>step</c> is a positive int literal, so the
    /// sequence only increases from a non-negative start. A user-defined <c>range</c> shadowing the
    /// builtin, keyword/spread arguments, or a possibly-negative start/step all disqualify.
    /// </summary>
    private bool RangeYieldsNonNegativeInts(Expression iterator)
    {
        if (iterator is not FunctionCall call
            || UnwrapParenthesized(call.Function) is not Identifier { Name: BuiltinNames.Range }
            || !call.KeywordArguments.IsEmpty
            || !ResolvesToBuiltinRange())
        {
            return false;
        }

        var args = call.Arguments;
        foreach (var arg in args)
        {
            if (arg is StarExpression or SpreadElement)
                return false;
        }

        return args.Length switch
        {
            // range(stop): values lie in [0, stop), so every value is >= 0.
            1 => true,
            // range(start, stop): the implicit +1 step keeps values >= start.
            2 => TryGetConstantIntIndex(args[0], out var start2) && start2 >= 0,
            // range(start, stop, step): a positive step keeps values >= start >= 0.
            3 => TryGetConstantIntIndex(args[0], out var start3) && start3 >= 0
                && TryGetConstantIntIndex(args[2], out var step3) && step3 > 0,
            _ => false
        };
    }

    /// <summary>
    /// True when the name <c>range</c> resolves to the builtin (not a user-defined function that
    /// shadows it), so <see cref="RangeYieldsNonNegativeInts"/> only trusts genuine range semantics.
    /// </summary>
    private bool ResolvesToBuiltinRange()
    {
        var range = ResolveBareCallee(BuiltinNames.Range);
        return range.Function is { } resolved && range.BuiltinOverloads?.Contains(resolved) == true;
    }

    /// <summary>
    /// Conservatively reports whether the simple name <paramref name="name"/> is rebound anywhere in
    /// <paramref name="body"/> — by assignment (including augmented, tuple/list unpacking, and star
    /// targets), variable declaration, a nested <c>for</c>/<c>with</c>/<c>except</c> binding, or a
    /// walrus expression. Container/member mutations (<c>xs[i] = v</c>, <c>o.f = v</c>) are not
    /// rebindings and do not count. Descends into all nested statements and expressions; when in
    /// doubt it errs toward "reassigned" so the non-negative induction-variable proof stays sound.
    /// </summary>
    private static bool IsNameReassignedIn(string name, IEnumerable<Statement> body)
    {
        var finder = new ReassignmentFinder(name);
        foreach (var stmt in body)
            finder.Visit(stmt);
        return finder.Found;
    }

    /// <summary>
    /// AST walker that sets <see cref="Found"/> when it encounters any rebinding of a target name.
    /// Relies on <see cref="AstVisitor"/> for full recursive descent; only the binding forms are
    /// overridden.
    /// </summary>
    private sealed class ReassignmentFinder : AstVisitor
    {
        private readonly string _name;

        public ReassignmentFinder(string name) => _name = name;

        public bool Found { get; private set; }

        private static bool TargetBindsName(Expression target, string name)
        {
            switch (target)
            {
                case Identifier id:
                    return id.Name == name;
                case StarExpression star:
                    return TargetBindsName(star.Operand, name);
                case TupleLiteral tuple:
                    return tuple.Elements.Any(e => TargetBindsName(e, name));
                // Index/member targets mutate a container; they do not rebind the simple name.
                default:
                    return false;
            }
        }

        public override void VisitAssignment(Assignment node)
        {
            if (TargetBindsName(node.Target, _name))
                Found = true;
            base.VisitAssignment(node);
        }

        public override void VisitVariableDeclaration(VariableDeclaration node)
        {
            if (node.Name == _name)
                Found = true;
            base.VisitVariableDeclaration(node);
        }

        public override void VisitForStatement(ForStatement node)
        {
            if (TargetBindsName(node.Target, _name))
                Found = true;
            base.VisitForStatement(node);
        }

        public override void VisitWithStatement(WithStatement node)
        {
            if (node.Items.Any(item => item.Target is Identifier id && id.Name == _name))
                Found = true;
            base.VisitWithStatement(node);
        }

        public override void VisitTryStatement(TryStatement node)
        {
            if (node.Handlers.Any(handler => handler.Name == _name))
                Found = true;
            base.VisitTryStatement(node);
        }

        public override void VisitWalrusExpression(WalrusExpression node)
        {
            if (node.Target == _name)
                Found = true;
            base.VisitWalrusExpression(node);
        }
    }

    private void CheckRaise(RaiseStatement raiseStmt)
    {
        // Bare raise (no exception) is only valid inside an except block
        if (raiseStmt.Exception == null && !_inExceptBlock)
        {
            AddError("Bare 'raise' statement can only be used inside an exception handler",
                raiseStmt.LineStart, raiseStmt.ColumnStart, code: DiagnosticCodes.Semantic.InvalidRaise,
                span: raiseStmt.Span);
        }

        if (raiseStmt.Exception != null)
        {
            CheckExpression(raiseStmt.Exception);
            RequireRaisedValueIsException(raiseStmt.Exception);
        }

        if (raiseStmt.Cause != null)
        {
            CheckExpression(raiseStmt.Cause);
        }
    }

    /// <summary>
    /// Requires the operand of <c>raise</c> to be an exception. Nothing checked this, so
    /// <c>raise b"abc"</c>, <c>raise 42</c> and <c>raise 701.5625</c> all passed semantic analysis
    /// and codegen faithfully emitted <c>throw &lt;non-Exception&gt;</c> — leaving the user a C#
    /// error naming a C# type (CS0029) for a Sharpy-level mistake (#1477, the #1035 class).
    ///
    /// <para>
    /// CPython agrees the program is wrong (<c>TypeError: exceptions must derive from
    /// BaseException</c>), and Axiom 1 makes it a compile-time error rather than a runtime one
    /// because <c>throw</c> requires <c>System.Exception</c>.
    /// </para>
    ///
    /// <para>
    /// Deliberately FAILS OPEN in three cases, so that a check whose job is to catch obvious
    /// nonsense cannot start refusing valid programs: when <c>Exception</c> itself does not
    /// resolve, when the operand's type is unknown (an error is already reported elsewhere), and
    /// when it is a type parameter — <c>raise t</c> for <c>t: T</c> carries no symbol to inherit
    /// from here, and an over-strict answer would be a new false positive rather than a fix.
    /// </para>
    /// </summary>
    private void RequireRaisedValueIsException(Expression raised)
    {
        var exceptionSymbol = _symbolTable.BuiltinRegistry.TryResolveClrType("Exception");
        if (exceptionSymbol == null)
        {
            return;
        }

        var raisedType = _semanticInfo.GetExpressionType(raised);
        if (raisedType == null || raisedType is UnknownType or TypeParameterType
            || IsExceptionSubtype(raisedType, exceptionSymbol))
        {
            return;
        }

        AddError(
            $"Cannot raise a value of type '{raisedType.GetDisplayName()}' — 'raise' requires an "
            + "exception, a value whose type derives from 'Exception'",
            raised.LineStart, raised.ColumnStart,
            code: DiagnosticCodes.Semantic.InvalidRaise,
            span: raised.Span);
    }

    private void CheckTry(TryStatement tryStmt)
    {
        // Try block has its own scope
        _symbolTable.EnterScope("try");
        _controlFlowDepth++;
        foreach (var stmt in tryStmt.Body)
            CheckStatement(stmt);
        _controlFlowDepth--;
        _symbolTable.ExitScope();

        // Each exception handler has its own scope
        foreach (var handler in tryStmt.Handlers)
        {
            _symbolTable.EnterScope("except");
            _controlFlowDepth++;
            _inExceptBlock = true;

            if (handler.IsExceptStar)
            {
                _inExceptStarBlock = true;

                // Validate: except* cannot catch ExceptionGroup itself (PEP 654)
                if (handler.ExceptionType != null && handler.ExceptionType.Name == "ExceptionGroup")
                {
                    AddError("'except*' cannot catch 'ExceptionGroup' directly; use 'except' instead",
                        handler.ExceptionType.LineStart, handler.ExceptionType.ColumnStart,
                        code: DiagnosticCodes.Semantic.ExceptStarCatchesExceptionGroup,
                        span: handler.ExceptionType.Span);
                }
            }

            // Classify the handler's exception type for EVERY handler, bound or not (#1235). Before
            // this the annotation was resolved only when there was an `as` binding, so an unbound
            // `except MyError:` for a generic MyError was never validated at all and reached codegen
            // as an open generic — CS0305 behind SPY0908. Bare `except:` carries no annotation.
            var classifiedExceptionType = handler.IsExceptStar || handler.ExceptionType == null
                ? null
                : ClassifyExceptHandlerType(handler, handler.ExceptionType);

            // An `except*` type is not classified (its binding is an ExceptionGroup and the emitter
            // maps the written type itself), but it is still a type position: resolved like an
            // annotation, so `except* NoSuchErr:` is SPY0202 rather than raw text behind SPY0908.
            if (handler.IsExceptStar && handler.ExceptionType != null)
                _typeResolver.ResolveEvaluatedType(
                    handler.ExceptionType, AnnotationPosition.Value, bareGenericFillsFromContext: true);

            // Register the 'as' variable binding (e.g., except ValueError as e:)
            if (handler.Name != null)
            {
                SemanticType exceptionType;
                if (handler.IsExceptStar)
                {
                    // In except* handlers, the 'as' variable is an ExceptionGroup
                    // wrapping the matched exception type, not the raw type itself
                    var exceptionGroupSymbol = _symbolTable.Lookup("ExceptionGroup") as TypeSymbol
                        ?? _symbolTable.BuiltinRegistry.TryResolveClrType("ExceptionGroup");
                    exceptionType = exceptionGroupSymbol != null
                        ? new UserDefinedType { Name = "ExceptionGroup", Symbol = exceptionGroupSymbol }
                        : _typeResolver.ResolveTypeAnnotation(
                            new TypeAnnotation { Name = "ExceptionGroup", LineStart = handler.LineStart, ColumnStart = handler.ColumnStart }, AnnotationPosition.Value);
                }
                else
                {
                    // The classified type is what the binding takes. For `except (A, B) as e:` that
                    // is the common base the catch clause binds at — previously the binding was typed
                    // as the TUPLE, which emitted `catch (ValueTuple<A, B> e)` (CS0155).
                    exceptionType = classifiedExceptionType
                        ?? (handler.ExceptionType != null
                            // Reached only when classification declined or refused; a bare generic
                            // there already has its own diagnosis, so this fallback must not add the
                            // annotation arity error on top (#1331).
                            ? _typeResolver.ResolveEvaluatedType(
                                handler.ExceptionType, AnnotationPosition.Value, bareGenericFillsFromContext: true)
                            : _typeResolver.ResolveTypeAnnotation(
                                new TypeAnnotation { Name = "Exception", LineStart = handler.LineStart, ColumnStart = handler.ColumnStart }, AnnotationPosition.Value));
                }

                var varSymbol = new VariableSymbol
                {
                    Name = handler.Name,
                    Kind = SymbolKind.Variable,
                    IsNameBacktickEscaped = handler.IsNameBacktickEscaped,
                    Type = exceptionType,
                    AccessLevel = AccessLevel.Public,
                    DeclarationLine = handler.LineStart,
                    DeclarationColumn = handler.ColumnStart,
                    NameDeclarationLine = handler.NameLineStart,
                    NameDeclarationColumn = handler.NameColumnStart,
                    NameDeclarationColumnEnd = handler.NameColumnEnd,
                    DeclarationSpan = handler.Span,
                    DeclaringFilePath = _currentFilePath
                };

                if (!TryReportNonVariableRedefinition(handler.Name, handler.LineStart, handler.ColumnStart, handler.Span))
                {
                    _symbolTable.Define(varSymbol);
                    SemanticBinding.SetVariableType(varSymbol, exceptionType);
                    _semanticInfo.SetExceptHandlerSymbol(handler, varSymbol);
                }
            }

            if (handler.Filter != null)
            {
                var filterType = CheckExpression(handler.Filter);
                if (filterType != null && filterType is not UnknownType && filterType != BuiltinType.Bool)
                {
                    AddError("Exception filter must be a boolean expression",
                        handler.Filter.LineStart, handler.Filter.ColumnStart,
                        code: DiagnosticCodes.Semantic.ExceptionFilterNotBoolean,
                        span: handler.Filter.Span);
                }
            }

            foreach (var stmt in handler.Body)
                CheckStatement(stmt);
            _inExceptBlock = false;
            _inExceptStarBlock = false;
            _controlFlowDepth--;
            _symbolTable.ExitScope();
        }

        // Else body has its own scope
        if (tryStmt.ElseBody.Length > 0)
        {
            _symbolTable.EnterScope("try-else");
            _controlFlowDepth++;
            foreach (var stmt in tryStmt.ElseBody)
                CheckStatement(stmt);
            _controlFlowDepth--;
            _symbolTable.ExitScope();
        }

        // Finally block has its own scope
        if (tryStmt.FinallyBody != null && tryStmt.FinallyBody.Length > 0)
        {
            foreach (var stmt in tryStmt.FinallyBody)
                ReportEscapingControlTransfer(stmt, insideLoop: false,
                    "finally", DiagnosticCodes.ValidationOverflow.FinallyControlTransfer,
                    reportYield: false);

            var previousInFinally = _inFinally;
            _inFinally = true;
            _symbolTable.EnterScope("finally");
            _controlFlowDepth++;
            foreach (var stmt in tryStmt.FinallyBody)
                CheckStatement(stmt);
            _controlFlowDepth--;
            _symbolTable.ExitScope();
            _inFinally = previousInFinally;
        }
    }

    /// <summary>
    /// Classifies an <c>except</c> handler's exception type and records what codegen must emit for it
    /// (#1235). Returns the type an <c>as</c> binding takes, or null when nothing was decided.
    /// <para>
    /// A handler has <b>no subject</b> — it tests whatever was thrown — so a bare generic name can
    /// never be filled and is always refused (SPY0345), which is what turns the open-generic CS0305
    /// into a diagnostic that names a spelling that works.
    /// </para>
    /// <para>
    /// The tuple spelling is Python's OR-of-exception-types. Unbound, it expands to one catch clause
    /// per element and already worked. <b>Bound</b>, it has to bind somewhere, and C# has no
    /// multi-type catch — so it lowers to a catch at the most specific shared base with an
    /// is-alternation filter. That base comes from <see cref="FindCommonExceptionBase"/>, the same
    /// helper <c>try[A | B]</c> uses for its Result error type: the two spellings ask the same
    /// question and must not answer it from two places. CPython semantics verified with python3 —
    /// the first textually matching handler wins, and <c>e</c> is bound to the raised instance —
    /// which is exactly how C# orders catch clauses and evaluates their filters.
    /// </para>
    /// <para>
    /// <b>There is deliberately no Exception-derivation check here.</b> One was added with this
    /// lowering and then <b>withdrawn</b> — it was removed because it is unsound, not because it was
    /// unwanted. Under <c>--incremental</c> a dependency served from the symbol cache comes back with
    /// its base chain missing (#1309), so the check refused <i>valid</i> user exception types on any
    /// build where their defining file was cached.
    /// </para>
    /// <para>
    /// <b>Restored</b> after #1309's fix: the incremental cache now serializes real symbols with
    /// <c>UnresolvedBaseName</c>, so the Phase 4b/4c inheritance machinery resolves CLR bases like
    /// <c>Exception</c> on warm builds. The check is sound and SPY0399 fires correctly.
    /// </para>
    /// </summary>
    private SemanticType? ClassifyExceptHandlerType(ExceptHandler handler, TypeAnnotation annotation)
    {
        var exceptionSymbol = _symbolTable.BuiltinRegistry.TryResolveClrType("Exception");

        if (annotation.Name == BuiltinNames.Tuple && annotation.TypeArguments.Length > 0)
        {
            var alternatives = new List<SemanticType>(annotation.TypeArguments.Length);
            var anyUnresolved = false;
            foreach (var element in annotation.TypeArguments)
            {
                // Each element is classified in its own right, so the unbound form's per-element
                // catch expansion has a recorded type to read for every clause it emits.
                var resolvedElement = ClassifyTypeTestAnnotation(
                    element, lodgeOn: element, subjectType: null,
                    site: TypeTestSite.Except, out var elementRefused)
                    ?? ResolveUnnamedExceptType(element, elementRefused);
                if (resolvedElement == null)
                    return null;

                // Every element is still resolved, so each misspelled one draws its own SPY0202.
                if (resolvedElement is UnknownType)
                {
                    anyUnresolved = true;
                    continue;
                }

                RequireExceptionDerivation(element, resolvedElement, exceptionSymbol);
                alternatives.Add(resolvedElement);
            }

            if (anyUnresolved)
                return SemanticType.Unknown;

            if (handler.Name == null)
            {
                // Unbound: the emitter expands one catch clause per element, so there is nothing for
                // an alternation to bind and recording one would describe a lowering nobody applies.
                return null;
            }

            var commonBase = ClampToExceptionBase(
                FindCommonExceptionBase(alternatives, exceptionSymbol), exceptionSymbol);

            // The base the clause binds at is spelled at this site too, written or not: its short name
            // is shadowed here exactly when a read of that name from here yields past a same-named
            // nested type (P78 review F7). Each element carries its own fact, recorded above.
            var bindAtShadowed = commonBase is UserDefinedType { Symbol: { } baseSymbol }
                && BareSpellingShadowed(_symbolTable.Resolve(baseSymbol.Name), baseSymbol);
            _semanticInfo.SetTypeTestType(annotation, commonBase, alternatives, bindAtShadowed);
            return commonBase;
        }

        var resolved = ClassifyTypeTestAnnotation(
            annotation, lodgeOn: annotation, subjectType: null,
            site: TypeTestSite.Except, out var refused)
            ?? ResolveUnnamedExceptType(annotation, refused);
        if (resolved != null)
            RequireExceptionDerivation(annotation, resolved, exceptionSymbol);
        return resolved;
    }

    /// <summary>
    /// A plain <c>except</c> type name the classifier declined without refusing names no type, and the
    /// classifier reports nothing for that — so it goes through the annotation resolver here, and the
    /// clause resolves exactly as an annotation does: same refusal (SPY0202), same symbol. Without it
    /// the unbound handler had no resolution at all: <c>except NoSuchErr:</c> and <c>except re.Error:</c>
    /// (python's name is <c>re.error</c>) reached codegen as raw text and failed behind SPY0908, while
    /// <c>def f(e: re.Error)</c> and the bound <c>except re.Error as e:</c> drew SPY0202. The result is
    /// what the <c>as</c> binding takes, so the bound form reports once, here, not again in its fallback.
    /// A refused cell (SPY0345) already has its one diagnostic; a spelling with type arguments or a
    /// modifier was resolved by the classifier itself.
    /// </summary>
    private SemanticType? ResolveUnnamedExceptType(TypeAnnotation annotation, bool refused)
    {
        if (refused
            || annotation.TypeArguments.Length > 0
            || annotation.IsOptional || annotation.IsCSharpNullable || annotation.IsResult)
            return null;

        return _typeResolver.ResolveEvaluatedType(
            annotation, AnnotationPosition.Value, bareGenericFillsFromContext: true);
    }

    /// <summary>
    /// Requires an <c>except</c> clause's type to derive from <c>Exception</c>.
    /// Fails open when <c>Exception</c> cannot be resolved, matching <c>try[E]</c>.
    /// Withdrawn in <c>6bd193925</c> because #1309 made inherited types invisible under warm
    /// caches — restored now that the incremental cache serializes real symbols (SPY0399).
    /// </summary>
    private void RequireExceptionDerivation(TypeAnnotation at, SemanticType resolved, TypeSymbol? exceptionSymbol)
    {
        if (exceptionSymbol == null || resolved is UnknownType || IsExceptionSubtype(resolved, exceptionSymbol))
            return;

        AddError(
            $"Type '{at.Name}' in an 'except' clause must be a subclass of 'Exception'",
            at.LineStart, at.ColumnStart,
            code: DiagnosticCodes.Semantic.TryExceptionTypeNotException,
            span: at.Span);
    }

    /// <summary>
    /// Belt-and-braces guard on the alternation's catch type: a common base that is not an
    /// <c>Exception</c> subtype becomes <c>Exception</c>, so <c>catch (object e)</c> — which is not
    /// legal C# — is unreachable. <see cref="RequireExceptionDerivation"/> enforces this at type-check
    /// time; this clamp is the codegen-time backstop that needs no inheritance data to be safe.
    /// </summary>
    private static SemanticType ClampToExceptionBase(SemanticType candidate, TypeSymbol? exceptionSymbol)
        => exceptionSymbol != null && !IsExceptionSubtype(candidate, exceptionSymbol)
            ? new UserDefinedType { Name = "Exception", Symbol = exceptionSymbol }
            : candidate;

    private void CheckWith(WithStatement withStmt)
    {
        if (withStmt.IsAsync && !_currentFunctionIsAsync)
        {
            AddError("'async with' can only be used inside 'async def' functions",
                withStmt.LineStart, withStmt.ColumnStart,
                code: DiagnosticCodes.Semantic.AwaitOutsideAsync, span: withStmt.Span);
        }

        // `assert_raises` is a marker with no runtime — `Unittest.AssertRaises` throws
        // NotSupportedException and its Dispose is empty by design. It works because the emitter
        // rewrites `with assert_raises(E):` away entirely. That rewrite used to name Xunit, so it
        // only ran inside a @test function and SPY0494 refused the form anywhere else (#1283); it
        // now lowers to a flag, a try/catch and a `Sharpy.AssertionError`, which any function can
        // hold, so the restriction is gone and SPY0494 is retired (#1413).

        // For `with assert_raises(E) as exc:`, define the capture variable in the enclosing scope so
        // it's accessible after the with block: codegen emits the capture as a flat statement there
        // rather than inside a block, in every function.
        if (withStmt.Items.Length == 1 && withStmt.Items[0].Target is Identifier arId
            && IsAssertRaisesExpression(withStmt.Items[0].ContextExpression))
        {
            var item = withStmt.Items[0];
            CheckExpression(item.ContextExpression);

            var exceptionType = ResolveAssertRaisesExceptionType(item.ContextExpression);
            var varSymbol = new VariableSymbol
            {
                Name = arId.Name,
                Kind = SymbolKind.Variable,
                IsNameBacktickEscaped = arId.IsNameBacktickEscaped,
                Type = exceptionType,
                AccessLevel = AccessLevel.Public,
                DeclarationLine = item.LineStart,
                DeclarationColumn = item.ColumnStart,
                NameDeclarationLine = arId.LineStart,
                NameDeclarationColumn = arId.ColumnStart,
                NameDeclarationColumnEnd = arId.ColumnEnd,
                DeclarationSpan = item.Span,
                DeclaringFilePath = _currentFilePath
            };
            if (!TryReportNonVariableRedefinition(arId.Name, item.LineStart, item.ColumnStart, item.Span))
            {
                _symbolTable.Define(varSymbol);
                SemanticBinding.SetVariableType(varSymbol, exceptionType);
                _semanticInfo.SetWithItemSymbol(item, varSymbol);
                _semanticInfo.SetIdentifierSymbol(arId, varSymbol);
            }
        }

        _symbolTable.EnterScope("with");
        _controlFlowDepth++;

        // Type-check each context expression and register 'as' variable bindings
        foreach (var item in withStmt.Items)
        {
            var exprType = CheckExpression(item.ContextExpression);

            // Determine context manager kind: IDisposable, IAsyncDisposable, or dunder protocol
            var cmKind = ResolveContextManagerKind(exprType, withStmt.IsAsync);
            if (cmKind == null)
            {
                var protocolDesc = withStmt.IsAsync
                    ? "__aenter__/__aexit__ or IAsyncDisposable"
                    : "__enter__/__exit__ or IDisposable";
                AddError(
                    $"Type '{exprType.GetDisplayName()}' does not implement {protocolDesc} and cannot be used in a {(withStmt.IsAsync ? "async " : "")}with statement",
                    item.ContextExpression.LineStart,
                    item.ContextExpression.ColumnStart,
                    code: DiagnosticCodes.Semantic.WithNotDisposable,
                    span: item.ContextExpression.Span);
            }
            else
            {
                var exitShape = ContextManagerExitShape.Simple;
                FunctionSymbol? exitMethod = null;
                if (cmKind.Value is ContextManagerKind.DunderProtocol or ContextManagerKind.AsyncDunderProtocol)
                {
                    var exitName = cmKind.Value == ContextManagerKind.AsyncDunderProtocol
                        ? DunderNames.Aexit : DunderNames.Exit;
                    var typeSymbol = GetTypeSymbolFromSemanticType(exprType);
                    exitMethod = typeSymbol?.Methods.FirstOrDefault(m => m.Name == exitName);
                    if (exitMethod != null && exitMethod.Parameters.Count == 4)
                        exitShape = ContextManagerExitShape.SuppressionCapable;
                }
                _semanticInfo.SetContextManagerLowering(item.ContextExpression,
                    new ContextManagerLowering(cmKind.Value, exitShape, exitMethod));
            }

            // Determine the type for the 'as' variable
            var asVarType = exprType;
            if (cmKind is ContextManagerKind.DunderProtocol or ContextManagerKind.AsyncDunderProtocol)
            {
                // The 'as' variable gets the return type of __enter__/__aenter__
                var enterType = GetDunderEnterReturnType(exprType, withStmt.IsAsync);
                if (enterType != null)
                    asVarType = enterType;
            }

            // Skip if already defined in the enclosing scope (assert_raises capture)
            if (item.Target is Identifier withId && !IsAssertRaisesExpression(item.ContextExpression))
            {
                var varSymbol = new VariableSymbol
                {
                    Name = withId.Name,
                    Kind = SymbolKind.Variable,
                    IsNameBacktickEscaped = withId.IsNameBacktickEscaped,
                    Type = asVarType,
                    AccessLevel = AccessLevel.Public,
                    DeclarationLine = item.LineStart,
                    DeclarationColumn = item.ColumnStart,
                    NameDeclarationLine = withId.LineStart,
                    NameDeclarationColumn = withId.ColumnStart,
                    NameDeclarationColumnEnd = withId.ColumnEnd,
                    DeclarationSpan = item.Span,
                    DeclaringFilePath = _currentFilePath
                };

                if (!TryReportNonVariableRedefinition(withId.Name, item.LineStart, item.ColumnStart, item.Span))
                {
                    _symbolTable.Define(varSymbol);
                    SemanticBinding.SetVariableType(varSymbol, asVarType);
                    _semanticInfo.SetWithItemSymbol(item, varSymbol);
                    _semanticInfo.SetIdentifierSymbol(withId, varSymbol);
                }
            }
            // `with CM() as (a, b):` binds the names of a tuple target, exactly as `for a, b in …`
            // does — python3 binds a=1, b=2 when __enter__ returns (1, "two"). The parser accepts
            // the target and the emitter already lowers it (GenerateStore's TupleLiteral arm), so
            // the binder is the only piece that was missing: without it every name in the target
            // was SPY0200 "Undefined identifier" at its first use (#1672 E2). The shared tuple
            // binder is the same one the for-statement uses, so nesting and per-element error
            // recovery behave identically.
            else if (item.Target is TupleLiteral withTuple && !IsAssertRaisesExpression(item.ContextExpression))
            {
                // The one unpacking rule binds the with-as target, star-aware at every depth, and
                // reports SPY0239 with the "in with statement" suffix (#1846).
                CheckUnpackingTargets(withTuple.Elements, asVarType, UnpackingPosition.WithStatement,
                    withTuple.LineStart, withTuple.ColumnStart, withTuple.Span);
                _semanticInfo.SetExpressionType(withTuple, asVarType);
            }
            else if (item.Target != null && !IsAssertRaisesExpression(item.ContextExpression))
            {
                CheckExpression(item.Target);
            }
        }

        foreach (var stmt in withStmt.Body)
            CheckStatement(stmt);

        _controlFlowDepth--;
        _symbolTable.ExitScope();
    }

    private void CheckDefer(DeferStatement deferStmt)
    {
        // A defer's cleanup runs on the exit paths of its enclosing block, so it is only
        // meaningful inside a function or method body. At module or class-body level there
        // is no scope to attach the cleanup to.
        if (_currentFunctionReturnType == null)
        {
            AddError(
                "'defer' can only appear inside a function or method body",
                deferStmt.LineStart, deferStmt.ColumnStart,
                code: DiagnosticCodes.Semantic.DeferOutsideFunction,
                span: deferStmt.Span);
        }

        // The deferred body lowers to a `finally` block, and C# forbids control-flow that
        // leaves a finally (CS0157). Reject return/yield/break/continue that would escape,
        // matching issue #1023's rule that "deferred blocks must not return a value".
        foreach (var stmt in deferStmt.Body)
            ReportEscapingControlTransfer(stmt, insideLoop: false,
                "defer", DiagnosticCodes.Semantic.DeferControlFlowEscape, reportYield: true);

        _symbolTable.EnterScope("defer");
        _controlFlowDepth++;

        foreach (var stmt in deferStmt.Body)
            CheckStatement(stmt);

        _controlFlowDepth--;
        _symbolTable.ExitScope();
    }

    /// <summary>
    /// Reports control-flow statements that would escape a restricted block (<c>defer</c> or
    /// <c>finally</c>). <c>return</c> always escapes; <c>break</c> and <c>continue</c> escape
    /// only when not enclosed by a loop declared inside the body. For <c>defer</c>, <c>yield</c>
    /// also escapes. Nested function/lambda bodies are not traversed.
    /// </summary>
    private void ReportEscapingControlTransfer(Statement stmt, bool insideLoop,
        string hostName, string code, bool reportYield)
    {
        switch (stmt)
        {
            case ReturnStatement ret:
                AddError(
                    $"'{hostName}' block must not contain 'return' — control cannot leave a {hostName} block",
                    ret.LineStart, ret.ColumnStart,
                    code: code, span: ret.Span);
                return;

            case YieldStatement y when reportYield:
                AddError(
                    $"'{hostName}' block must not contain 'yield' — control cannot leave a {hostName} block",
                    y.LineStart, y.ColumnStart,
                    code: code, span: y.Span);
                return;

            case BreakStatement brk when !insideLoop:
                AddError(
                    $"'{hostName}' block must not contain 'break' that exits the enclosing loop",
                    brk.LineStart, brk.ColumnStart,
                    code: code, span: brk.Span);
                return;

            case ContinueStatement cont when !insideLoop:
                AddError(
                    $"'{hostName}' block must not contain 'continue' that exits the enclosing loop",
                    cont.LineStart, cont.ColumnStart,
                    code: code, span: cont.Span);
                return;

            // Loops introduce a new break/continue target, so break/continue inside them
            // stay within the deferred body. return/yield still escape, so keep descending.
            case WhileStatement w:
                foreach (var s in w.Body)
                    ReportEscapingControlTransfer(s, insideLoop: true, hostName, code, reportYield);
                foreach (var s in w.ElseBody)
                    ReportEscapingControlTransfer(s, insideLoop: true, hostName, code, reportYield);
                return;

            case ForStatement f:
                foreach (var s in f.Body)
                    ReportEscapingControlTransfer(s, insideLoop: true, hostName, code, reportYield);
                foreach (var s in f.ElseBody)
                    ReportEscapingControlTransfer(s, insideLoop: true, hostName, code, reportYield);
                return;

            case IfStatement ifs:
                foreach (var s in ifs.ThenBody)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                foreach (var elif in ifs.ElifClauses)
                    foreach (var s in elif.Body)
                        ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                foreach (var s in ifs.ElseBody)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                return;

            case WithStatement with:
                foreach (var s in with.Body)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                return;

            case TryStatement t:
                foreach (var s in t.Body)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                foreach (var h in t.Handlers)
                    foreach (var s in h.Body)
                        ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                foreach (var s in t.ElseBody)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                foreach (var s in t.FinallyBody)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                return;

            case DeferStatement nested:
                foreach (var s in nested.Body)
                    ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                return;

            case MatchStatement matchStmt:
                foreach (var matchCase in matchStmt.Cases)
                    foreach (var s in matchCase.Body)
                        ReportEscapingControlTransfer(s, insideLoop, hostName, code, reportYield);
                return;

            case DecoratedStatement decorated:
                ReportEscapingControlTransfer(decorated.Statement, insideLoop, hostName, code, reportYield);
                return;

            // FunctionDef / ClassDef / lambdas open their own scope: a return inside them
            // belongs to that scope, not the deferred block, so we stop here.
            default:
                return;
        }
    }

    private static bool IsAssertRaisesExpression(Expression expr)
        => AssertRaisesForm.IsCall(UnwrapParenthesized(expr));

    private SemanticType ResolveAssertRaisesExceptionType(Expression contextExpr)
    {
        if (contextExpr is FunctionCall { Arguments.Length: 1 } call)
        {
            var argType = CheckExpression(call.Arguments[0]);
            if (argType is UserDefinedType udt)
                return udt;
        }
        return SemanticType.Unknown;
    }

    /// <summary>
    /// Resolves the context manager kind for a type used in a with statement.
    /// Returns null if the type cannot be used as a context manager.
    /// </summary>
    private ContextManagerKind? ResolveContextManagerKind(SemanticType type, bool isAsync)
    {
        if (isAsync)
        {
            // Async with: check async dunder protocol first, then IAsyncDisposable
            if (HasContextManagerProtocol(type, isAsync: true))
                return ContextManagerKind.AsyncDunderProtocol;
            if (IsAsyncDisposableType(type))
                return ContextManagerKind.AsyncDisposable;
            return null;
        }

        // Sync with: check dunder protocol first, then IDisposable
        if (HasContextManagerProtocol(type, isAsync: false))
            return ContextManagerKind.DunderProtocol;
        if (IsDisposableType(type))
            return ContextManagerKind.Disposable;
        return null;
    }

    /// <summary>
    /// Checks whether a user-defined type has the context manager dunder protocol.
    /// For sync: requires both __enter__ and __exit__.
    /// For async: requires both __aenter__ and __aexit__.
    /// </summary>
    private bool HasContextManagerProtocol(SemanticType type, bool isAsync)
    {
        var typeSymbol = GetTypeSymbolFromSemanticType(type);
        if (typeSymbol == null)
            return false;

        var enterName = isAsync ? DunderNames.Aenter : DunderNames.Enter;
        var exitName = isAsync ? DunderNames.Aexit : DunderNames.Exit;

        bool hasEnter = typeSymbol.Methods.Any(m => m.Name == enterName);
        bool hasExit = typeSymbol.Methods.Any(m => m.Name == exitName);
        return hasEnter && hasExit;
    }

    /// <summary>
    /// Gets the return type of __enter__ or __aenter__ for the 'as' variable binding.
    /// Returns null if the method is not found or has no return type.
    /// </summary>
    private SemanticType? GetDunderEnterReturnType(SemanticType type, bool isAsync)
    {
        var typeSymbol = GetTypeSymbolFromSemanticType(type);
        if (typeSymbol == null)
            return null;

        var enterName = isAsync ? DunderNames.Aenter : DunderNames.Enter;
        var enterMethod = typeSymbol.Methods.FirstOrDefault(m => m.Name == enterName);
        if (enterMethod?.ReturnType != null && enterMethod.ReturnType is not VoidType)
        {
            var returnType = enterMethod.ReturnType;
            if (isAsync && returnType is TaskType taskType && taskType.ResultType != null)
                returnType = taskType.ResultType;
            return returnType;
        }

        // Default: return self type (common pattern for __enter__)
        return type;
    }

    private void CheckAssert(AssertStatement assertStmt)
    {
        // The same condition rule `if`/`while` enforce, which `assert` was missing: Sharpy has no
        // implicit truthiness, so a non-boolean test is an error rather than an emptiness check.
        // Skipped inside a @test function, where the emitter rewrites the whole assert into a
        // framework assertion and the test expression is deliberately not lowered as an ordinary
        // boolean expression.
        if (!_inTestFunction)
        {
            var (assertTruthTestable, testType) = CheckTruthinessTest(assertStmt.Test);
            if (!assertTruthTestable)
            {
                ReportNotTruthTestable(assertStmt.Test, testType, "Assert condition must be boolean");
            }
        }
        else
        {
            CheckExpression(assertStmt.Test);
        }

        if (assertStmt.Message != null)
        {
            CheckExpression(assertStmt.Message);
        }

        // `assert x is not None` narrows x for the rest of the enclosing scope: if the assert fails
        // execution halts, so the positive branch always holds afterward. This narrowing is applied via
        // the CFG dataflow (the assert generates facts that flow to following statements, #1042), and
        // read-site resolution materializes the accessor per node (#1081).
    }

    /// <summary>
    /// Checks whether a type implements IDisposable (required for 'with' statement / C# 'using').
    /// </summary>
    private bool IsDisposableType(SemanticType type)
    {
        // Builtin types with a CLR backing type (e.g., TextFile from open())
        // Only IDisposable needs this check — async disposable builtins don't exist yet.
        if (type is BuiltinType bt && bt.ClrType != null)
            return typeof(System.IDisposable).IsAssignableFrom(bt.ClrType);

        return IsImplementingInterface(type, typeof(System.IDisposable), "IDisposable");
    }

    /// <summary>
    /// Checks whether a type implements IAsyncDisposable (required for 'async with' / C# 'await using').
    /// </summary>
    private bool IsAsyncDisposableType(SemanticType type)
    {
        return IsImplementingInterface(type, typeof(System.IAsyncDisposable), "IAsyncDisposable");
    }

    /// <summary>
    /// Checks whether a type implements a given CLR interface by name and/or CLR type assignability.
    /// Handles UnknownType passthrough, Nullable/Optional unwrapping, UserDefinedType and GenericType checks.
    /// </summary>
    private bool IsImplementingInterface(SemanticType type, Type clrInterface, string interfaceName)
    {
        // Unknown type: skip to avoid cascading errors
        if (type is UnknownType)
            return true;

        // Nullable/Optional: check underlying type
        if (type is NullableType nullable)
            return IsImplementingInterface(nullable.UnderlyingType, clrInterface, interfaceName);
        if (type is OptionalType optional)
            return IsImplementingInterface(optional.UnderlyingType, clrInterface, interfaceName);

        // User-defined types: check CLR type or interface list
        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            if (udt.Symbol.ClrType != null)
                return clrInterface.IsAssignableFrom(udt.Symbol.ClrType);

            var allInterfaces = CollectAllInterfaces(udt.Symbol);
            foreach (var iface in allInterfaces)
            {
                if (iface.Name == interfaceName)
                    return true;
                if (iface.ClrType != null && clrInterface.IsAssignableFrom(iface.ClrType))
                    return true;
            }

            return false;
        }

        // Generic types backed by a symbol (e.g., List<T>, Dict<K,V>)
        if (type is GenericType gt)
        {
            var sym = _symbolTable.Lookup(gt.Name) as TypeSymbol;
            if (sym?.ClrType != null)
                return clrInterface.IsAssignableFrom(sym.ClrType);
            return false;
        }

        // All other types (builtins without CLR type, functions, tuples, etc.)
        return false;
    }

    /// <summary>
    /// Puts every <c>const</c> field of the type whose body the checker is standing in into scope,
    /// so the body's declarations resolve each other in any order (C# resolves const dependency
    /// order itself). Idempotent, and confined to consts: an INSTANCE field is deliberately not
    /// visible by bare name, which is the class-scope rule R-Y enforces.
    /// </summary>
    private void DefineTypeBodyConstFields()
    {
        if (_currentClass == null || !SymbolTable.IsClassLikeScope(_symbolTable.CurrentScope.Name))
            return;

        foreach (var field in _currentClass.Fields)
        {
            if (field.IsConstant)
                _symbolTable.TryDefine(field);
        }
    }

    /// <summary>
    /// Whether NameResolver declared (or refused) <paramref name="varDecl"/> before the checker saw
    /// it: a field or const directly in a type body, or a const directly in the module body. Never a
    /// <c>let</c> (refused in a type body by TypeBodyStatementValidator, never registered), never a
    /// declaration under a block or a function (<see cref="AtNonDeclaringPosition"/>), whose
    /// verdicts are the checker's own.
    /// </summary>
    private bool IsNameResolverOwnedDeclaration(VariableDeclaration varDecl)
    {
        if (varDecl.IsLet || AtNonDeclaringPosition)
            return false;
        var scopeName = _symbolTable.CurrentScope.Name;
        return SymbolTable.IsClassLikeScope(scopeName)
            || (varDecl.IsConst && SymbolTable.ClassifyScope(scopeName) == SymbolTable.ScopeKind.Module);
    }

    /// <summary>
    /// Resolves a constant NAME to its folded value for <see cref="TrueDivisionRules"/>: the const symbol the
    /// name denotes in the current scope (same backtick rule as the integer fold), or null.
    /// </summary>
    private TrueDivisionRules.ConstantLookup ConstantLookup => new(LookupFoldedConst, LookupQualifiedConst);

    /// <summary>
    /// The const a qualified divisor names: a type member the checker resolved (<c>C.K</c>), or a module
    /// export (<c>a.SCALE</c> after <c>import a</c>) — the imported symbol carries its folded value.
    /// </summary>
    private VariableSymbol? LookupQualifiedConst(MemberAccess member)
    {
        if (_semanticInfo.GetMemberAccessResolution(member)?.Member is VariableSymbol resolved)
            return resolved;
        return member.Object is Identifier root
            && _symbolTable.Lookup(root.Name) is ModuleSymbol module
            && module.TryGetExport(member.Member, out var exported)
                ? exported as VariableSymbol
                : null;
    }

    private VariableSymbol? LookupFoldedConst(Identifier id)
    {
        var sym = _symbolTable.Lookup(id.Name);
        if (sym != null && id.IsNameBacktickEscaped != sym.IsNameBacktickEscaped)
            return null;
        return sym as VariableSymbol is { IsConstant: true } vs ? vs : null;
    }

    private void TryFoldConstantValue(
        VariableSymbol symbol, SemanticType declaredType, Expression? initializer)
    {
        if (initializer == null)
            return;

        var info = Registry.PrimitiveCatalog.GetPrimitiveInfo(declaredType);
        if (Registry.PrimitiveCatalog.IsFloatingPoint(declaredType) || Registry.PrimitiveCatalog.IsDecimal(declaredType))
        {
            // The `/` divisor rule reads a float/decimal const's value (#2517).
            symbol.FloatConstantValue = TrueDivisionRules.FoldFloatConstant(initializer, ConstantLookup, declaredType);
            return;
        }

        if (info?.Kind is not (Registry.PrimitiveCatalog.NumericKind.SignedInteger
                or Registry.PrimitiveCatalog.NumericKind.UnsignedInteger))
            return;

        System.Numerics.BigInteger? ResolveConstant(Identifier id)
        {
            var sym = _symbolTable.Lookup(id.Name);
            if (sym != null && id.IsNameBacktickEscaped != sym.IsNameBacktickEscaped)
                return null;
            return sym is VariableSymbol { IsConstant: true, ConstantValue: not null } vs
                ? vs.ConstantValue
                : null;
        }

        if (IntegerConstantEvaluator.TryGetConstantInteger(initializer, out var folded, ResolveConstant))
            symbol.ConstantValue = folded;
    }
}
