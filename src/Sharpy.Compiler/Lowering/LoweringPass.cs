using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Lowering;

/// <summary>
/// Builds the lowering IR from the type-checked AST. A single deterministic top-down walk visits
/// each AST node exactly once and produces exactly one IR node per lowered construct, keyed back to
/// the originating AST node in the <see cref="IrCompilation.Index"/> (Design Decision 1a).
/// </summary>
/// <remarks>
/// <para>
/// The pass runs <b>once per project, after <c>SemanticInfo.MergeFrom</c></b> (Design Decision 2),
/// so it observes the merged, project-level semantic facts rather than a per-file slice. It reads
/// each materialized fact — never re-deriving one — so no new inference enters code generation
/// (emitter purity, B2, is preserved).
/// </para>
/// <para>
/// In E2 Phase 1 the pass emits only totality wrappers
/// (<see cref="IrOpaqueExpression"/>/<see cref="IrOpaqueStatement"/>); the typed nodes exist in the
/// vocabulary and later migration phases switch individual constructs onto them. The output is not
/// yet read by any backend.
/// </para>
/// </remarks>
internal sealed partial class LoweringPass
{
    /// <summary>
    /// Lowers every module to its IR form and returns the whole-project
    /// <see cref="IrCompilation"/> together with the AST-to-IR index.
    /// </summary>
    /// <param name="modules">The modules to lower, each paired with its source file path. The
    /// caller supplies these in a deterministic (source-path-ordered) sequence so the resulting
    /// module order does not depend on enumeration order.</param>
    /// <param name="semanticInfo">The merged, project-level semantic facts.</param>
    /// <param name="semanticBinding">The project's frozen symbol-to-type bindings: an INPUT the pass reads
    /// a variable's declared slot from (<c>GetVariableType</c> of its root binding, as the checker's
    /// <c>DeclaredBindingType</c> does), not a table (P82 #2443).</param>
    /// <param name="symbolTable">The global symbol table. Consumed by later migration phases; the
    /// v1 opaque lowering does not need it.</param>
    public IrCompilation Lower(
        IReadOnlyList<(string FilePath, Module Ast)> modules,
        SemanticInfo semanticInfo,
        SemanticBinding semanticBinding,
        SymbolTable symbolTable)
    {
        var state = new LoweringState(semanticBinding);

        var irModules = ImmutableArray.CreateBuilder<IrModule>(modules.Count);
        foreach (var (filePath, ast) in modules)
        {
            var body = ImmutableArray.CreateBuilder<IrStatement>(ast.Body.Length);
            foreach (var statement in ast.Body)
                body.Add(LowerStatement(statement, semanticInfo, state));
            irModules.Add(new IrModule(filePath, body.ToImmutable()));
        }

        AssertMarksConsumed(state);

        return new IrCompilation(irModules.ToImmutable(), new IrIndex(state.Index), state.WithItems, state.GeneratorFunctions)
        {
            GeneratorQualifiedNames = state.GeneratorQualifiedNames,
        };
    }

    /// <summary>
    /// The mark-then-consume side map is empty once the walk is done: every tuple element an
    /// unpacking marked (<see cref="MarkWrappedTupleElements"/>) is consumed when
    /// <see cref="LowerExpression"/> reaches it. A leftover mark is an element the walk never
    /// lowered, whose store would silently lose its Optional wrap.
    /// </summary>
    private static void AssertMarksConsumed(LoweringState state)
    {
        if (state.WrappedElements.Count == 0)
            return;

        var leftover = state.WrappedElements.Keys.First();
        throw new InternalCompilerErrorException("LoweringPass",
            $"{state.WrappedElements.Count} Optional-wrapped tuple element mark(s) were never consumed "
            + $"(first: {leftover.GetType().Name})",
            leftover);
    }

    private static IrStatement LowerStatement(Statement statement, SemanticInfo semanticInfo, LoweringState state)
    {
        // Record the generator-routing fact on the IR (E2 #1056, migrates _generatorFunctions's
        // codegen consumers). The walk visits every FunctionDef — module, method, and nested — so
        // this captures them all. yield emission stays in the emitter (Roslyn builds the machine).
        if (statement is FunctionDef functionDef && semanticInfo.IsGenerator(functionDef))
        {
            state.GeneratorFunctions.Add(functionDef);
            // Python's __qualname__ (#2057, R-IF): the runtime prints `<generator object K.items>`.
            state.GeneratorQualifiedNames[functionDef] = string.Concat(state.QualifiedNamePrefix) + functionDef.Name;
        }

        if (statement is WithStatement withStatement)
            return LowerWithStatement(withStatement, semanticInfo, state);

        // A defer lowers to an explicit scope-exit guard rather than an opaque wrapper (E2 #1056,
        // migrates the defer transform). The suite-split/LIFO nesting stays emitter-side.
        if (statement is DeferStatement deferStatement)
        {
            var guard = LowerDefer(deferStatement, semanticInfo, state);
            state.Index[deferStatement] = guard;
            return guard;
        }

        // __qualname__'s nesting: a class contributes `C.`, a function `f.<locals>.` (Python's
        // spelling), to everything declared inside it. The switch is deliberately partial: only the
        // statements that open a __qualname__ scope have an arm; every other statement adds nothing.
        var scopeName = statement switch
        {
            ClassDef classDef => classDef.Name + ".",
            StructDef structDef => structDef.Name + ".",
            InterfaceDef interfaceDef => interfaceDef.Name + ".",
            EnumDef enumDef => enumDef.Name + ".",
            FunctionDef def => def.Name + ".<locals>.",
            _ => null,
        };
        if (scopeName != null)
            state.QualifiedNamePrefix.Add(scopeName);

        // An augmented assignment on a mutable collection carries its in-place mutator on the IR
        // node (P82 #2443, migrates _augmentedAssignMutations): the classifier the checker validated
        // the RHS with, over the target's recorded type. Every other assignment stays opaque.
        if (statement is Assignment assignment
            && AugmentedCollectionAssignment.Classify(assignment, semanticInfo.GetExpressionType(assignment.Target))?.ClrName
                is { } mutationMethod)
        {
            var mutation = new IrCollectionMutation(mutationMethod, SpanOf(assignment),
                LowerChildren(assignment, semanticInfo, state));
            state.Index[assignment] = mutation;
            return mutation;
        }

        // A payload store into a narrowed Optional slot re-wraps (R-T; P82 #2443, migrates
        // _optionalStoreWraps): a plain, augmented or `??=` store to an identifier carries the slot on
        // the statement; an unpacking from a tuple literal marks each element stored into a narrowed
        // Optional target, which LowerExpression wraps when it reaches the element.
        //
        // An assignment's recorded operator lowering (P82 tranche 3, #2443, plan-92249e D1) rides on
        // the store wrap when there is one (`x //= 2` into a narrowed `int?`), else on an
        // IrOperatorAssignment: precedence is mutation, wrap (with operator), operator, opaque.
        if (statement is Assignment storeAssignment)
        {
            var assignmentOperator = semanticInfo.GetOperatorLoweringForIr(storeAssignment);
            if (OptionalStoreWrapOf(storeAssignment, semanticInfo, state) is { } wrapAs)
            {
                var storeWrap = new IrOptionalStoreWrap(wrapAs,
                    assignmentOperator?.Kind ?? OperatorLoweringKind.Native, assignmentOperator?.NarrowTo,
                    SpanOf(storeAssignment), LowerChildren(storeAssignment, semanticInfo, state));
                state.Index[storeAssignment] = storeWrap;
                return storeWrap;
            }

            if (assignmentOperator is not null)
            {
                var operatorAssignment = new IrOperatorAssignment(assignmentOperator.Kind, assignmentOperator.NarrowTo,
                    SpanOf(storeAssignment), LowerChildren(storeAssignment, semanticInfo, state));
                state.Index[storeAssignment] = operatorAssignment;
                return operatorAssignment;
            }

            if (storeAssignment.Operator == AssignmentOperator.Assign
                && storeAssignment.Target is TupleLiteral unpackTargets)
            {
                MarkWrappedTupleElements(unpackTargets.Elements, storeAssignment.Value, semanticInfo, state);
            }
        }

        // A decorator's arguments are not child nodes, but the emitter generates a bracket
        // attribute's arguments as C# constant expressions (`@[obsolete("m", 1 == 2)]`), reading
        // their lowering facts from the IR like any other expression. They lower first, in source
        // order, ahead of the statement's own children.
        var decoratorArguments = DecoratorArgumentsOf(statement);
        var loweredDecoratorArguments = ImmutableArray.CreateBuilder<IrNode>(decoratorArguments.Count);
        foreach (var argument in decoratorArguments)
            loweredDecoratorArguments.Add(LowerExpression(argument, semanticInfo, state));

        var children = LowerChildren(statement, semanticInfo, state);
        if (loweredDecoratorArguments.Count > 0)
            children = loweredDecoratorArguments.ToImmutable().AddRange(children);

        // A `match None:` scrutinee carries the typed-null cast on the IR (P82 #2443, migrates
        // _matchScrutineeLowerings).
        if (statement is MatchStatement { Scrutinee: var statementScrutinee })
            children = TypeNullScrutinee(statementScrutinee, children, state);

        if (scopeName != null)
            state.QualifiedNamePrefix.RemoveAt(state.QualifiedNamePrefix.Count - 1);

        // A `try` whose handlers (or tuple-handler types) an earlier handler already covers carries
        // which catches to emit (#2363): the classifier the SPY0488 warning reads. A bound tuple
        // handler carries the base it catches at and the alternatives it filters on (#1235; P82
        // tranche 3, #2443, plan-92249e D5).
        if (statement is TryStatement tryStatement
            && ExceptHandlerReachability.Classify(tryStatement, semanticInfo) is var verdicts
            && PlanAlternations(tryStatement, verdicts, semanticInfo) is var alternations
            && (verdicts.Any(v => v.PrunesAnything) || alternations.Any(a => a != null)))
        {
            var plans = verdicts
                .Select((v, i) => new IrHandlerPlan(!v.IsUnreachable, v.TypeReachable, alternations[i]))
                .ToImmutableArray();
            var planned = new IrPlannedTry(plans, SpanOf(tryStatement), children);
            state.Index[tryStatement] = planned;
            return planned;
        }

        var ir = new IrOpaqueStatement(statement, SpanOf(statement), children);
        state.Index[statement] = ir;
        return ir;
    }

    /// <summary>
    /// The alternation catch of each handler of <paramref name="tryStatement"/>, aligned with its
    /// handlers: for <c>except (A, B) as e:</c>, the common base the checker recorded on the tuple
    /// annotation and its alternatives, restricted to the types the handler's verdict keeps (so the
    /// emitter filters nothing); null for any other handler (#1235; P82 tranche 3, #2443,
    /// plan-92249e D5). An <c>except*</c> try has no alternation: its handlers lower as a group.
    /// </summary>
    private static ImmutableArray<IrAlternationCatch?> PlanAlternations(
        TryStatement tryStatement, ImmutableArray<ExceptHandlerVerdict> verdicts, SemanticInfo semanticInfo)
    {
        var handlers = tryStatement.Handlers;
        var alternations = ImmutableArray.CreateBuilder<IrAlternationCatch?>(handlers.Length);
        foreach (var (handler, verdict) in handlers.Zip(verdicts))
        {
            if (handler.IsExceptStar
                || handler.Name == null
                || handler.ExceptionType is not { } annotation
                || semanticInfo.GetExceptAlternativesForIr(annotation) is not { } alternatives)
            {
                alternations.Add(null);
                continue;
            }

            var bindAt = semanticInfo.GetTypeTestType(annotation)
                ?? throw new InvalidOperationException(
                    $"An except alternation at line {handler.LineStart} recorded no bind-at type.");
            var emitted = alternatives
                .Where((_, typeIndex) => verdict.TypeReachable[typeIndex])
                .ToImmutableArray();

            // Each element carries its own spelling fact (P78 review F7), keyed on its annotation —
            // the elements are the alternatives, in source order.
            var emittedShadowed = annotation.TypeArguments
                .Where((_, typeIndex) => verdict.TypeReachable[typeIndex])
                .Select(semanticInfo.IsTypeTestBareSpellingShadowed)
                .ToImmutableArray();
            alternations.Add(new IrAlternationCatch(
                bindAt, emitted, semanticInfo.IsTypeTestBareSpellingShadowed(annotation), emittedShadowed));
        }

        return alternations.MoveToImmutable();
    }

    /// <summary>
    /// Lowers a <c>with</c> statement, producing an <see cref="IrWithItem"/> per item that carries
    /// the context-manager kind (E2 #1056, migrates _contextManagerKinds). The statement itself
    /// stays an opaque wrapper — its structural <c>using</c>/try lowering is Phase 3 — and each
    /// context expression is lowered exactly once, referenced by both the opaque children and its
    /// <see cref="IrWithItem"/>, preserving totality. A <c>WithItem</c> is not an AST
    /// <see cref="Node"/>, so the IrWithItems live in a dedicated reference-keyed lookup rather than
    /// the node-keyed index.
    /// </summary>
    private static IrStatement LowerWithStatement(WithStatement withStatement, SemanticInfo semanticInfo, LoweringState state)
    {
        var children = ImmutableArray.CreateBuilder<IrNode>();

        // WithStatement.GetChildNodes yields context expressions and targets, then body statements —
        // mirror that order so the opaque children match a plain LowerChildren walk (totality).
        foreach (var item in withStatement.Items)
        {
            var contextExpr = LowerExpression(item.ContextExpression, semanticInfo, state);
            children.Add(contextExpr);

            if (item.Target != null)
                children.Add(LowerExpression(item.Target, semanticInfo, state));

            var lowering = semanticInfo.GetContextManagerLoweringForIr(item.ContextExpression);
            if (lowering != null)
            {
                // _withItemSymbols is an ISemanticQuery/LSP fact, not a codegen consumer, so the
                // as-variable (AsVar) is not folded here — deferred (see report).
                state.WithItems[item] = new IrWithItem(contextExpr, lowering.Kind, lowering.ExitShape,
                    lowering.ExitMethod, null, item.Span ?? TextSpan.Empty);
            }
        }

        foreach (var bodyStatement in withStatement.Body)
            children.Add(LowerStatement(bodyStatement, semanticInfo, state));

        var ir = new IrOpaqueStatement(withStatement, SpanOf(withStatement), children.ToImmutable());
        state.Index[withStatement] = ir;
        return ir;
    }

    private static IrExpression LowerExpression(Expression expression, SemanticInfo semanticInfo, LoweringState state)
    {
        IrExpression ir = expression switch
        {
            // Constant-folded integer exponentiation lowers to a leaf constant: the operands are
            // folded away, so they are not lowered or indexed (E2 #1056, migrates _foldedIntegerConstants).
            //
            // WHY ONLY `**` FOLDS UNCONDITIONALLY (#1335). This is not the first step of a general
            // constant-folding policy — it exists because `**` has no C# operator, so an unfolded
            // constant power would have to emit a `CheckedIntPow` call for a value already known at
            // compile time. `+ - *` deliberately ride Roslyn's own constant folding instead: SPY0348
            // guarantees no overflowing constant reaches the emitter, so `print(2 + 3)` emits `2 + 3`
            // and the C# compiler folds it. Sharpy-side folding of those operators happens only under
            // the opt-in `opt_const_fold` pass (ConstFoldPass). Emitting fewer decisions here keeps the
            // generated C# readable and keeps one folding authority per operator family.
            BinaryOp binOp when TryLowerFoldedPower(binOp, semanticInfo) is { } folded => folded,
            // Equality (==/!=) carries its lowering strategy on the IR node (E2 #1056, migrates
            // _binaryOpLowerings).
            BinaryOp { Operator: BinaryOperator.Equal or BinaryOperator.NotEqual } eqOp
                => LowerEqualityComparison(eqOp, semanticInfo, state),
            // Any other operator — a binary or unary operator, or a super operator application — whose
            // key has a recorded operator lowering carries it on the IR node (P82 tranche 3, #2443,
            // plan-92249e D1); with no entry it stays opaque and reads (Native, null). A type test the
            // checker resolved as an identity comparison against an enum member (`x is Color.RED`,
            // #2669) is one more such operator: its entry is the identity lowering.
            BinaryOp or UnaryOp or FunctionCall or TypeCheck when semanticInfo.GetOperatorLoweringForIr(expression) is { } operatorLowering
                => new IrOperatorExpression(expression, operatorLowering.Kind, operatorLowering.NarrowTo,
                    semanticInfo.GetExpressionType(expression), SpanOf(expression),
                    LowerChildren(expression, semanticInfo, state)),
            // Index access (obj[i]) carries its lowering strategy on the IR node (E2 #1056, migrates
            // _indexAccessLowerings).
            IndexAccess indexAccess => LowerIndexAccess(indexAccess, semanticInfo, state),
            // Member access (obj.member) carries the static-extension-dispatch and resolved-CLR-name
            // facts on the IR node (E2 #1056, migrates _staticExtensionDispatches / _resolvedClrMemberNames).
            MemberAccess memberAccess when TryLowerMemberAccess(memberAccess, semanticInfo, state) is { } irMember
                => irMember,
            // List/set/dict comprehensions carry their imperative-loop decisions on the IR node
            // (E2 #1056, migrates the comprehension transform). Dict-spread comprehensions are a
            // separate transform and stay opaque for now.
            GeneratorExpression genExpr
                => LowerGeneratorExpression(genExpr, semanticInfo, state),
            ListComprehension listComp
                => LowerComprehension(listComp, BuiltinNames.List, listComp.Clauses,
                    listComp.Element is SpreadElement, semanticInfo, state),
            SetComprehension setComp
                => LowerComprehension(setComp, BuiltinNames.Set, setComp.Clauses,
                    setComp.Element is SpreadElement, semanticInfo, state),
            DictComprehension dictComp
                => LowerComprehension(dictComp, BuiltinNames.Dict, dictComp.Clauses,
                    elementIsSpread: false, semanticInfo, state),
            // A None-bodied lambda against a void delegate carries the body elision on the IR node
            // (P82 #2443, migrates _lambdaBodyLowerings).
            LambdaExpression lambda when IsElidedNoneBodyLambda(lambda, semanticInfo)
                => LowerElidedNoneBodyLambda(lambda, semanticInfo, state),
            // A `match None` expression's scrutinee carries the typed-null cast on the IR (P82 #2443,
            // migrates _matchScrutineeLowerings).
            MatchExpression matchExpr
                => new IrOpaqueExpression(matchExpr, semanticInfo.GetExpressionType(matchExpr), SpanOf(matchExpr),
                    TypeNullScrutinee(matchExpr.Scrutinee, LowerChildren(matchExpr, semanticInfo, state), state)),
            // A walrus rebinding a narrowed Optional slot with a payload wraps at its own site
            // (P82 #2443, migrates _optionalStoreWraps' walrus entries; owner ruling D2 "S2").
            WalrusExpression walrus when OptionalWalrusWrapOf(walrus, semanticInfo, state) is { } walrusWrapAs
                => new IrOptionalWalrusStore(walrusWrapAs, semanticInfo.GetExpressionType(walrus), SpanOf(walrus),
                    LowerChildren(walrus, semanticInfo, state)),
            _ => new IrOpaqueExpression(expression, semanticInfo.GetExpressionType(expression), SpanOf(expression),
                LowerChildren(expression, semanticInfo, state)),
        };

        // A tuple element an unpacking stores into a narrowed Optional target: its own node becomes
        // the single child of the wrap, so a fact it carries (a walrus store, an index access, a
        // foldable operation) stays in the tree (D2: one node per key, the element's nested).
        if (state.WrappedElements.Remove(expression, out var elementWrapAs))
            ir = new IrOptionalWrappedElement(elementWrapAs, ir.Type, ir.Span, ImmutableArray.Create<IrNode>(ir));

        state.Index[expression] = ir;
        return ir;
    }

    /// <summary>
    /// The declared slot of a variable: its root binding's type, read binding-first as the checker's
    /// <c>DeclaredBindingType</c> reads it (<c>SemanticBinding.GetVariableType</c>, else the symbol's
    /// own <c>Type</c> when the binding is unset).
    /// </summary>
    private static SemanticType? DeclaredSlotOf(Symbol? symbol, SemanticInfo semanticInfo, LoweringState state)
    {
        if (symbol is not VariableSymbol variable)
            return null;
        var root = semanticInfo.GetRootBinding(variable);
        var bound = state.SemanticBinding.GetVariableType(root);
        return bound != SemanticType.Unknown ? bound : root.Type;
    }

    /// <summary>
    /// D1 (a)/(b): the store into <paramref name="target"/> was recorded at a payload type under a
    /// declared Optional slot — the checker's payload branch, the only one that leaves a non-Optional
    /// type on the target under an Optional slot (an Unknown type is an error the store skipped).
    /// </summary>
    private static OptionalType? PayloadStoreWrapOf(Identifier target, SemanticInfo semanticInfo, LoweringState state)
        => DeclaredSlotOf(semanticInfo.GetIdentifierSymbol(target), semanticInfo, state) is OptionalType slot
            && semanticInfo.GetExpressionType(target) is not (OptionalType or UnknownType)
            ? slot
            : null;

    /// <summary>
    /// The Optional slot an assignment's stored value re-wraps into, or <c>null</c> (D1 (a), (c), (d)).
    /// (a) A plain <c>=</c> to an identifier recorded at the payload type. (c) An augmented operator on
    /// an identifier with an Optional slot (an un-narrowed one is refused, SPY0222; the in-place
    /// collection mutation is decided before this). (d) A <c>??=</c> whose value is not itself
    /// Optional, into an identifier's declared slot or a member/index target's recorded (declared)
    /// type.
    /// </summary>
    private static OptionalType? OptionalStoreWrapOf(Assignment assignment, SemanticInfo semanticInfo, LoweringState state)
    {
        switch (assignment.Operator)
        {
            case AssignmentOperator.Assign:
                return assignment.Target is Identifier plainTarget
                    ? PayloadStoreWrapOf(plainTarget, semanticInfo, state)
                    : null;

            case AssignmentOperator.NullCoalesceAssign:
                {
                    var slot = assignment.Target is Identifier coalesceTarget
                        ? DeclaredSlotOf(semanticInfo.GetIdentifierSymbol(coalesceTarget), semanticInfo, state)
                        : semanticInfo.GetExpressionType(assignment.Target);
                    return slot is OptionalType optionalSlot
                        && semanticInfo.GetExpressionType(assignment.Value) is not OptionalType
                        ? optionalSlot
                        : null;
                }

            default:
                return assignment.Target is Identifier augmentedTarget
                    && DeclaredSlotOf(semanticInfo.GetIdentifierSymbol(augmentedTarget), semanticInfo, state)
                        is OptionalType augmentedSlot
                    ? augmentedSlot
                    : null;
        }
    }

    /// <summary>
    /// D1 (b): pairs a tuple target with a spread-free tuple-literal value by position (recursing into
    /// nested tuple targets, as the checker's unpacking does) and marks each value element whose
    /// identifier target took a payload store under a narrowed Optional slot.
    /// </summary>
    private static void MarkWrappedTupleElements(
        ImmutableArray<Expression> targets, Expression value, SemanticInfo semanticInfo, LoweringState state)
    {
        if (AstHelper.UnwrapParenthesized(value) is not TupleLiteral literal
            || literal.Elements.Any(e => e is SpreadElement)
            || targets.Any(t => t is StarExpression)
            || literal.Elements.Length != targets.Length)
        {
            return;
        }

        for (var i = 0; i < targets.Length; i++)
        {
            switch (targets[i])
            {
                case Identifier target when PayloadStoreWrapOf(target, semanticInfo, state) is { } wrapAs:
                    state.WrappedElements[literal.Elements[i]] = wrapAs;
                    break;
                case TupleLiteral nested:
                    MarkWrappedTupleElements(nested.Elements, literal.Elements[i], semanticInfo, state);
                    break;
            }
        }
    }

    /// <summary>
    /// D1 (e): a walrus that rebinds a narrowed Optional slot with a payload — its recorded type is
    /// the payload exactly on the checker's wrap branch (the slot on the void and the else branches,
    /// Unknown on an error).
    /// </summary>
    private static OptionalType? OptionalWalrusWrapOf(WalrusExpression walrus, SemanticInfo semanticInfo, LoweringState state)
        => DeclaredSlotOf(semanticInfo.GetWalrusSymbol(walrus), semanticInfo, state) is OptionalType slot
            && semanticInfo.GetExpressionType(walrus) is not (OptionalType or UnknownType)
            ? slot
            : null;

    /// <summary>
    /// A lambda whose body, through grouping parentheses, is <c>None</c> and whose recorded type
    /// returns void (<c>f = lambda: None</c>): the C# delegate is an <c>Action</c>, so the body is an
    /// empty block (#1514). A lambda under a value-returning slot (<c>g: () -> str | None = lambda:
    /// None</c>) keeps its body (<c>() => null</c>).
    /// </summary>
    private static bool IsElidedNoneBodyLambda(LambdaExpression lambda, SemanticInfo semanticInfo)
        => AstHelper.UnwrapParenthesized(lambda.Body) is NoneLiteral
            && semanticInfo.GetExpressionType(lambda) is Semantic.FunctionType { ReturnType: VoidType };

    /// <summary>
    /// Lowers a None-bodied void lambda (<see cref="IsElidedNoneBodyLambda"/>): the children lower as
    /// for any expression, then the body's node is replaced, in place, by an
    /// <see cref="IrElidedNoneBody"/> holding the same children, so the tree stays total and ordered.
    /// </summary>
    private static IrOpaqueExpression LowerElidedNoneBodyLambda(
        LambdaExpression lambda, SemanticInfo semanticInfo, LoweringState state)
    {
        var children = LowerChildren(lambda, semanticInfo, state);
        var body = state.Index[lambda.Body];
        var elided = new IrElidedNoneBody(body.Type, body.Span, body.Children);

        return new IrOpaqueExpression(lambda, semanticInfo.GetExpressionType(lambda), SpanOf(lambda),
            Splice(lambda.Body, body, elided, children, state));
    }

    /// <summary>
    /// A match scrutinee that is, through grouping parentheses, <c>None</c> — the type checker's
    /// #1526 policy condition (<c>ApplyVoidScrutineePolicy</c>), over a <c>NoneLiteral</c> whose type
    /// is always <c>None</c> (void). An AST-kind predicate: no other scrutinee is cast.
    /// </summary>
    private static bool IsTypedNullScrutinee(Expression scrutinee)
        => AstHelper.UnwrapParenthesized(scrutinee) is NoneLiteral;

    /// <summary>
    /// Replaces, in place, a <see cref="IsTypedNullScrutinee"/> scrutinee's lowered node — the index
    /// entry and its slot among the match's <paramref name="children"/> — by an
    /// <see cref="IrTypedNullScrutinee"/> holding the same children, so the tree stays total and
    /// ordered. Any other scrutinee leaves <paramref name="children"/> as they are.
    /// </summary>
    private static ImmutableArray<IrNode> TypeNullScrutinee(
        Expression scrutinee, ImmutableArray<IrNode> children, LoweringState state)
    {
        if (!IsTypedNullScrutinee(scrutinee))
            return children;

        var lowered = state.Index[scrutinee];
        var typed = new IrTypedNullScrutinee(lowered.Type, lowered.Span, lowered.Children);
        return Splice(scrutinee, lowered, typed, children, state);
    }

    /// <summary>
    /// Replaces the already-lowered node of <paramref name="ast"/> by <paramref name="replacement"/>
    /// in both places it lives: the index entry and its slot among the parent's
    /// <paramref name="children"/>. Exactly one slot holds <paramref name="lowered"/> (by reference),
    /// because the child walk lowers each AST node once; a miss or a second hit would break the
    /// tree's totality, so it is an internal compiler error rather than a silent no-op.
    /// </summary>
    private static ImmutableArray<IrNode> Splice(
        Node ast, IrNode lowered, IrNode replacement, ImmutableArray<IrNode> children, LoweringState state)
    {
        var builder = children.ToBuilder();
        var replaced = 0;
        for (var i = 0; i < builder.Count; i++)
        {
            if (ReferenceEquals(builder[i], lowered))
            {
                builder[i] = replacement;
                replaced++;
            }
        }

        if (replaced != 1)
        {
            throw new InternalCompilerErrorException("LoweringPass",
                $"splicing the lowered {ast.GetType().Name} into its parent replaced {replaced} child slot(s), expected 1",
                ast);
        }

        state.Index[ast] = replacement;
        return builder.ToImmutable();
    }

    private static IrEqualityComparison LowerEqualityComparison(BinaryOp binOp, SemanticInfo semanticInfo, LoweringState state)
    {
        var left = LowerExpression(binOp.Left, semanticInfo, state);
        var right = LowerExpression(binOp.Right, semanticInfo, state);
        return new IrEqualityComparison(
            left,
            right,
            semanticInfo.GetBinaryOpLoweringForIr(binOp),
            // A reflected `==`/`!=` (#1719) records its operator lowering on the same key (D1).
            semanticInfo.GetOperatorLoweringForIr(binOp)?.Kind ?? OperatorLoweringKind.Native,
            semanticInfo.GetExpressionType(binOp),
            SpanOf(binOp));
    }

    /// <summary>
    /// Lowers a member access to an <see cref="IrMemberAccess"/> when it carries a member-keyed
    /// lowering fact — a static-extension dispatch (E2 #1056, migrates _staticExtensionDispatches) or
    /// a resolved CLR member name (migrates _resolvedClrMemberNames). Returns <c>null</c> (falls back
    /// to an opaque wrapper) for ordinary member accesses that carry neither.
    /// </summary>
    private static IrMemberAccess? TryLowerMemberAccess(MemberAccess memberAccess, SemanticInfo semanticInfo, LoweringState state)
    {
        var extensionDispatch = semanticInfo.GetStaticExtensionDispatchForIr(memberAccess);
        var resolvedClrMemberName = semanticInfo.GetResolvedClrMemberNameForIr(memberAccess);
        if (extensionDispatch is null && resolvedClrMemberName is null)
            return null;

        var receiver = LowerExpression(memberAccess.Object, semanticInfo, state);
        return new IrMemberAccess(
            receiver,
            extensionDispatch,
            resolvedClrMemberName,
            semanticInfo.GetExpressionType(memberAccess),
            SpanOf(memberAccess));
    }

    private static IrIndexAccess LowerIndexAccess(IndexAccess indexAccess, SemanticInfo semanticInfo, LoweringState state)
    {
        var receiver = LowerExpression(indexAccess.Object, semanticInfo, state);
        var argument = LowerExpression(indexAccess.Index, semanticInfo, state);
        return new IrIndexAccess(
            receiver,
            ImmutableArray.Create(argument),
            semanticInfo.GetIndexAccessLoweringForIr(indexAccess),
            semanticInfo.GetExpressionType(indexAccess),
            SpanOf(indexAccess));
    }

    /// <summary>
    /// Re-derives a constant integer power (<c>base ** exponent</c>) into an <see cref="IrConstant"/>,
    /// mirroring the type checker's <c>TryFoldIntegerPower</c> fold conditions exactly (same pure
    /// <see cref="IntegerConstantEvaluator"/>). Returns <c>null</c> when the expression is not a folded
    /// constant power. The result-type (<c>int</c>/<c>long</c>) is read from the already-inferred
    /// expression type; overflow beyond <c>long</c> errored earlier (SPY0328) and never reaches here,
    /// but is guarded defensively.
    /// </summary>
    private static IrConstant? TryLowerFoldedPower(BinaryOp binOp, SemanticInfo semanticInfo)
    {
        if (binOp.Operator != BinaryOperator.Power)
            return null;

        if (!IntegerConstantEvaluator.TryGetConstantInteger(binOp.Left, out var baseValue)
            || !IntegerConstantEvaluator.TryGetConstantInteger(binOp.Right, out var exponent))
            return null;

        // Negative exponents keep the runtime (double) path; a constant exponent larger than int32
        // can never produce a fixed-width result. Both mirror TryFoldIntegerPower.
        if (exponent.Sign < 0 || exponent > int.MaxValue)
            return null;

        var result = System.Numerics.BigInteger.Pow(baseValue, (int)exponent);
        var resultType = semanticInfo.GetExpressionType(binOp);

        if (resultType == SemanticType.ULong)
        {
            if (result < 0 || result > ulong.MaxValue)
                return null;
            return new IrConstant((ulong)result, resultType, SpanOf(binOp));
        }

        if (result < long.MinValue || result > long.MaxValue)
            return null;

        return new IrConstant((long)result, resultType, SpanOf(binOp));
    }

    private static ImmutableArray<IrNode> LowerChildren(Node node, SemanticInfo semanticInfo, LoweringState state)
    {
        ImmutableArray<IrNode>.Builder? builder = null;
        foreach (var child in node.GetChildNodes())
        {
            builder ??= ImmutableArray.CreateBuilder<IrNode>();
            switch (child)
            {
                case Statement statement:
                    builder.Add(LowerStatement(statement, semanticInfo, state));
                    break;
                case Expression expression:
                    builder.Add(LowerExpression(expression, semanticInfo, state));
                    break;
                default:
                    // Structural helper nodes (comprehension clauses, subscript dimensions, ...)
                    // are neither Expression nor Statement and get no IR node of their own in v1;
                    // flatten through them so their Expression/Statement descendants still lower to
                    // exactly one IR node each.
                    builder.AddRange(LowerChildren(child, semanticInfo, state));
                    break;
            }
        }

        return builder?.ToImmutable() ?? ImmutableArray<IrNode>.Empty;
    }

    private static TextSpan SpanOf(Node node) => node.Span ?? TextSpan.Empty;

    /// <summary>
    /// The decorators a statement carries. Decorators are not child nodes, so the child walk never
    /// reaches their arguments; this names every AST statement with a <c>Decorators</c> property
    /// (<c>DecoratorCoverageTests</c> checks the list against the AST by reflection).
    /// </summary>
    internal static ImmutableArray<Decorator> DecoratorsOf(Statement statement) => statement switch
    {
        DecoratedStatement s => s.Decorators,
        VariableDeclaration s => s.Decorators,
        FunctionDef s => s.Decorators,
        ClassDef s => s.Decorators,
        StructDef s => s.Decorators,
        InterfaceDef s => s.Decorators,
        EnumDef s => s.Decorators,
        PropertyDef s => s.Decorators,
        UnionDef s => s.Decorators,
        EventDef s => s.Decorators,
        _ => ImmutableArray<Decorator>.Empty,
    };

    /// <summary>
    /// Every argument expression of <paramref name="statement"/>'s decorators — positional, then
    /// keyword values — in source order.
    /// </summary>
    internal static IReadOnlyList<Expression> DecoratorArgumentsOf(Statement statement)
    {
        var decorators = DecoratorsOf(statement);
        if (decorators.IsEmpty)
            return Array.Empty<Expression>();

        var arguments = new List<Expression>();
        foreach (var decorator in decorators)
        {
            arguments.AddRange(decorator.Arguments);
            foreach (var keyword in decorator.KeywordArguments)
                arguments.Add(keyword.Value);
        }

        return arguments;
    }

    /// <summary>
    /// Mutable accumulation state for a single lowering run: the reference-keyed AST→IR index and the
    /// with-item lookup. A <c>WithItem</c> is not an AST <see cref="Node"/>, so it cannot live in the
    /// node-keyed <see cref="Index"/>; both use reference equality because AST records have value
    /// equality but must be distinguished by identity (same discipline as SemanticInfo's side-tables).
    /// </summary>
    private sealed class LoweringState
    {
        public LoweringState(SemanticBinding semanticBinding) => SemanticBinding = semanticBinding;

        /// <summary>The pass input the declared slot of a variable is read from (<see cref="DeclaredSlotOf"/>).</summary>
        public SemanticBinding SemanticBinding { get; }

        public Dictionary<Node, IrNode> Index { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Tuple-literal elements an unpacking assignment stores into a narrowed Optional target, marked
        /// before the assignment's children lower and consumed when <see cref="LowerExpression"/> reaches
        /// each one.
        /// </summary>
        public Dictionary<Expression, OptionalType> WrappedElements { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<WithItem, IrWithItem> WithItems { get; } = new(ReferenceEqualityComparer.Instance);
        public HashSet<FunctionDef> GeneratorFunctions { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<FunctionDef, string> GeneratorQualifiedNames { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The enclosing class/function segments of the statement being lowered (<c>C.</c>, <c>f.&lt;locals&gt;.</c>).</summary>
        public List<string> QualifiedNamePrefix { get; } = new();
    }
}

/// <summary>
/// The lowering IR for an entire project: one <see cref="IrModule"/> per source file, the
/// <see cref="IrIndex"/> mapping each originating AST node back to its IR node, and the
/// <see cref="WithItems"/> lookup for <c>with</c>-item facts (with-items are not AST nodes).
/// </summary>
/// <param name="Modules">The per-file IR modules, in source-path order.</param>
/// <param name="Index">The AST-to-IR index (transitional scaffolding, Design Decision 1a).</param>
/// <param name="WithItems">Reference-keyed lookup from a <c>with</c>-item to its lowered
/// <see cref="IrWithItem"/> (E2 #1056, migrates _contextManagerKinds).</param>
/// <param name="GeneratorFunctions">Reference-keyed set of the <c>FunctionDef</c>s that are
/// generators (E2 #1056, migrates _generatorFunctions's codegen consumers). Both this and
/// <see cref="WithItems"/> are IR side-lookups pending typed function/with nodes.</param>
internal sealed record IrCompilation(
    ImmutableArray<IrModule> Modules,
    IrIndex Index,
    IReadOnlyDictionary<WithItem, IrWithItem> WithItems,
    IReadOnlySet<FunctionDef> GeneratorFunctions)
{
    private static readonly IReadOnlyDictionary<Expression, IrConstant> EmptyFolds =
        new Dictionary<Expression, IrConstant>(ReferenceEqualityComparer.Instance);

    private static readonly IReadOnlyDictionary<Expression, IrLoweredLoop> EmptyLoops =
        new Dictionary<Expression, IrLoweredLoop>(ReferenceEqualityComparer.Instance);

    private static readonly IReadOnlyDictionary<FunctionDef, string> EmptyQualifiedNames =
        new Dictionary<FunctionDef, string>(ReferenceEqualityComparer.Instance);

    private static readonly IReadOnlySet<ListLiteral> EmptyStackLiterals =
        new HashSet<ListLiteral>(ReferenceEqualityComparer.Instance);

    public static IrCompilation Empty { get; } = new(
        ImmutableArray<IrModule>.Empty,
        new IrIndex(new Dictionary<Node, IrNode>(ReferenceEqualityComparer.Instance)),
        new Dictionary<WithItem, IrWithItem>(ReferenceEqualityComparer.Instance),
        new HashSet<FunctionDef>(ReferenceEqualityComparer.Instance));

    /// <summary>
    /// AST expressions the E3 const-folding pass (<c>opt_const_fold</c>, #640) reduced to a compile-time
    /// <see cref="IrConstant"/>, keyed by the expression node the AST-driven emitter will generate. Empty
    /// unless the pass ran for a module, so the default (flag-off) emitter path is byte-identical. The
    /// pass manager fills it from the rewritten modules' <see cref="IrConstant.SourceAst"/> entries.
    /// </summary>
    public IReadOnlyDictionary<Expression, IrConstant> FoldedConstants { get; init; } = EmptyFolds;

    /// <summary>
    /// Comprehensions the E3 comprehension pass (<c>opt_comprehension_fusion</c>, #1057) optimized,
    /// keyed by the comprehension AST node the emitter generates. Empty unless the pass ran, so the
    /// default emitter path is byte-identical; the emitter reads the optimized <see cref="IrLoweredLoop"/>
    /// from here in preference to the initial-lowering copy in <see cref="Index"/>.
    /// </summary>
    public IReadOnlyDictionary<Expression, IrLoweredLoop> OptimizedComprehensions { get; init; } = EmptyLoops;

    /// <summary>
    /// List literals the E3 stack-collections pass (<c>opt_stack_collections</c>, #1057) proved
    /// non-escaping (their only use is as a <c>for</c>-statement iterator), keyed by the literal AST
    /// node the emitter generates. The emitter emits <c>new T[] { ... }</c> for exactly these literals
    /// instead of the <c>Sharpy.List</c> wrapper. Empty unless the pass ran for a module, so the default
    /// (flag-off) emitter path is byte-identical; the pass manager fills it from the rewritten modules'
    /// <see cref="IrStackArray"/> nodes.
    /// </summary>
    public IReadOnlySet<ListLiteral> StackAllocatedLiterals { get; init; } = EmptyStackLiterals;

    /// <summary>
    /// Whether <paramref name="functionDef"/> is a generator (its body contains <c>yield</c>), read
    /// by code generation to route iterator/method emission. Replaces the emitter's former
    /// <c>SemanticInfo.IsGenerator</c> read (E2 #1056).
    /// </summary>
    public bool IsGenerator(FunctionDef functionDef) => GeneratorFunctions.Contains(functionDef);

    /// <summary>
    /// Python's <c>__qualname__</c> of each generator function (<c>gen</c>, <c>K.items</c>,
    /// <c>main.&lt;locals&gt;.inner</c>), computed from the source nesting by the lowering walk.
    /// Code generation stamps it on the emitted iterator method so the runtime prints a generator
    /// object as python does, <c>&lt;generator object K.items&gt;</c>, without running it (#2057, R-IF).
    /// </summary>
    public IReadOnlyDictionary<FunctionDef, string> GeneratorQualifiedNames { get; init; } = EmptyQualifiedNames;

    /// <summary>The <see cref="GeneratorQualifiedNames"/> entry of a generator function, or null.</summary>
    public string? GeneratorQualifiedName(FunctionDef functionDef)
        => GeneratorQualifiedNames.TryGetValue(functionDef, out var name) ? name : null;
}

/// <summary>
/// The lowering IR for a single source file: the lowered top-level statements.
/// </summary>
/// <param name="FilePath">The source file this module was lowered from.</param>
/// <param name="Body">The lowered top-level statements, in source order.</param>
internal sealed record IrModule(string FilePath, ImmutableArray<IrStatement> Body);

/// <summary>
/// A reference-keyed map from AST node to the IR node it lowered to. This is transitional
/// scaffolding: while the emitter still dispatches over the AST, a migrated fact is read by looking
/// the AST node up here and reading the IR node's field (Design Decision 1a). It is owned by the
/// <c>Lowering</c> component, built once post-merge, and never itself merged.
/// </summary>
internal sealed class IrIndex : IReadOnlyDictionary<Node, IrNode>
{
    private readonly IReadOnlyDictionary<Node, IrNode> _map;

    public IrIndex(IReadOnlyDictionary<Node, IrNode> map) => _map = map;

    /// <inheritdoc/>
    public IrNode this[Node key] => _map[key];

    /// <inheritdoc/>
    public IEnumerable<Node> Keys => _map.Keys;

    /// <inheritdoc/>
    public IEnumerable<IrNode> Values => _map.Values;

    /// <inheritdoc/>
    public int Count => _map.Count;

    /// <inheritdoc/>
    public bool ContainsKey(Node key) => _map.ContainsKey(key);

    /// <inheritdoc/>
    public bool TryGetValue(Node key, [MaybeNullWhen(false)] out IrNode value) => _map.TryGetValue(key, out value);

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<Node, IrNode>> GetEnumerator() => _map.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _map.GetEnumerator();
}
