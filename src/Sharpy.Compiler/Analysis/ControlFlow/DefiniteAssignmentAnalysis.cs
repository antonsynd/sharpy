using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Validation;
using Sharpy.Compiler.Shared;
using State = System.Collections.Immutable.ImmutableHashSet<Sharpy.Compiler.Analysis.ControlFlow.TrackedLocal>;

namespace Sharpy.Compiler.Analysis.ControlFlow;

/// <summary>
/// Definite assignment of a body's <see cref="TrackedLocals"/>: a read is accepted when every path from the entry block
/// to it assigns the local.
/// </summary>
/// <remarks>
/// <para>One walk (<see cref="Walker"/>) both credits the stores and judges the reads, in evaluation order, so a read
/// before the store in one expression is refused and one after it is not. An expression has two states, one per truth value
/// (C# §9.4.4), which a condition hands to its two branches.</para>
/// <para>A closure, a lambda or a nested <c>def</c>, runs when it is called, which the graph does not know. Its read of a
/// local is accepted when the local is assigned where the closure is made, or when some block of the body or some other
/// closure assigns it. The second does not hold for a name a keyword introduces in an expression: such a name is a
/// fresh one on each pass, so a later store is another name's.</para>
/// </remarks>
internal static class DefiniteAssignmentAnalysis
{
    /// <summary>A read of a local that not every path to it assigns.</summary>
    internal readonly record struct Violation(TrackedLocal Local, Identifier ReadSite);

    /// <summary>
    /// The result of the two passes over suppression edges (#1839).
    /// </summary>
    /// <param name="Violations">The reads that are unassigned even when those edges are ignored: refused, SPY0600.</param>
    /// <param name="RuntimeChecked">
    /// The reads that are unassigned only when those edges are honoured: an <c>UnboundLocalError</c> at run time.
    /// </param>
    /// <param name="Flagged">
    /// The locals whose assignedness a suppression edge can change: the emitter gives each an assigned-flag.
    /// </param>
    internal readonly record struct Result(
        IReadOnlyList<Violation> Violations,
        IReadOnlyList<Violation> RuntimeChecked,
        IReadOnlySet<TrackedLocal> Flagged)
    {
        internal static readonly Result Empty = new(Array.Empty<Violation>(), Array.Empty<Violation>(), State.Empty);
    }

    /// <summary>Judges every read of <paramref name="locals"/> in the body, and of the names its lambdas introduce.</summary>
    /// <param name="cfg">The analyzed body's graph.</param>
    /// <param name="body">
    /// The analyzed body's statements, a function's or an accessor's: its nested <c>def</c>s are found here.
    /// </param>
    /// <param name="locals">The body's tracked locals.</param>
    /// <param name="semanticInfo">The recorded symbols the reads and stores resolve through.</param>
    public static Result Analyze(
        ControlFlowGraph cfg, IReadOnlyList<Statement> body, TrackedLocals locals, SemanticInfo semanticInfo)
    {
        if (locals.All.Count == 0 && !locals.Lambdas.Any(IntroducesInExpression))
            return Result.Empty;

        // What each block assigns whatever it starts with, and what its condition adds to each of its two branches.
        var closures = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        var collector = new Walker(locals, static (_, _) => { }, (closure, _) => closures.Add(closure));
        var assignedInBlock = new Dictionary<BasicBlock, HashSet<TrackedLocal>>();
        var edgeAssigned = new Dictionary<BasicBlock, (HashSet<TrackedLocal> WhenTrue, HashSet<TrackedLocal> WhenFalse)>();
        foreach (var block in cfg.Blocks)
        {
            var after = collector.Block(block, State.Empty);
            assignedInBlock[block] = new HashSet<TrackedLocal>(after.Either);
            if (!after.WhenTrue.SetEquals(after.WhenFalse))
                edgeAssigned[block] = (new HashSet<TrackedLocal>(after.WhenTrue), new HashSet<TrackedLocal>(after.WhenFalse));
        }
        closures.UnionWith(TypeChecker.N6OwnNodes(body).OfType<FunctionDef>());

        // The strict pass ignores suppression edges: the `with` completes normally.
        var universe = new HashSet<TrackedLocal>(locals.All);
        var (strictIn, strictOut) = MustAssignDataflow.RunFixpoint(cfg, universe, assignedInBlock, edgeAssigned, honourSuppression: false);

        // Keyed by the read: a block's nodes can be walked more than once (a deferred body is built at each exit).
        var violations = new Dictionary<Identifier, TrackedLocal>(ReferenceEqualityComparer.Instance);
        var runtimeChecked = new Dictionary<Identifier, TrackedLocal>(ReferenceEqualityComparer.Instance);
        var assignedWhereMade = new HashSet<Identifier>(ReferenceEqualityComparer.Instance);
        var reachedStrictly = new HashSet<BasicBlock>();
        Judge(strictIn, strictOut, honourSuppression: false, (read, local, _) => violations.TryAdd(read, local));

        // The lenient pass honours them: an exception in the body can be swallowed before the body's assignment ran. Without
        // one it is the strict pass again.
        var flagged = State.Empty;
        var storedByCall = State.Empty;
        if (cfg.Blocks.Any(static block => block.SuppressionPredecessors.Count > 0))
        {
            var (lenientIn, lenientOut) = MustAssignDataflow.RunFixpoint(cfg, universe, assignedInBlock, edgeAssigned, honourSuppression: true);

            // The call that assigns an `out` argument sets no assigned-flag, so the flag is no answer where such a call may
            // have run: the read is refused. A closure's call may have run anywhere.
            var callsBefore = OutStoresBefore(cfg, locals);
            var callsInClosures = closures.SelectMany(OutArgumentsIn).SelectMany(locals.StoredBy).ToHashSet();
            Judge(lenientIn, lenientOut, honourSuppression: true, (read, local, block) =>
                (callsInClosures.Contains(local) || callsBefore[block].Contains(local) ? violations : runtimeChecked).TryAdd(read, local));

            flagged = cfg.Blocks.Where(block => block != cfg.Entry)
                .SelectMany(block => strictIn[block].Except(lenientIn[block]))
                .ToImmutableHashSet();
            storedByCall = callsInClosures.Concat(callsBefore.Values.SelectMany(static calls => calls)).ToImmutableHashSet();
        }

        var assignedSomewhere = new HashSet<TrackedLocal>(assignedInBlock.Values.SelectMany(static assigned => assigned));
        assignedSomewhere.UnionWith(closures.SelectMany(closure => StoresIn(closure, locals)));
        foreach (var read in closures.SelectMany(ReadsIn))
        {
            if (locals.ReadBy(read) is not [var local, ..])
                continue;
            if (!assignedWhereMade.Contains(read) && (local.IntroducedByKeyword || !assignedSomewhere.Contains(local)))
                violations.TryAdd(read, local);
            else if (flagged.Contains(local))
                (storedByCall.Contains(local) ? violations : runtimeChecked).TryAdd(read, local);
        }

        foreach (var lambda in closures.OfType<LambdaExpression>())
        {
            var runWhenCalled = lambda.Parameters.Where(static parameter => parameter.IsLateBound)
                .Select(static parameter => parameter.DefaultValue).OfType<Expression>().Append(lambda.Body);
            foreach (var violation in runWhenCalled.SelectMany(expression => AnalyzeOwnNames(expression, semanticInfo)))
                violations.TryAdd(violation.ReadSite, violation.Local);
        }

        return new Result(
            Violations(violations),
            Violations(runtimeChecked.Where(read => !violations.ContainsKey(read.Key))),
            flagged);

        void Judge(
            Dictionary<BasicBlock, HashSet<TrackedLocal>> inSets,
            Dictionary<BasicBlock, HashSet<TrackedLocal>> outSets,
            bool honourSuppression,
            Action<Identifier, TrackedLocal, BasicBlock> unassigned)
        {
            var current = cfg.Entry;
            var walker = new Walker(
                locals,
                (read, state) =>
                {
                    if (locals.ReadBy(read) is [var local, ..] candidates && !candidates.Any(state.Contains))
                        unassigned(read, local, current);
                },
                (closure, state) =>
                {
                    // Only the pass that judges the block's own reads says what is assigned there.
                    if (!honourSuppression || !reachedStrictly.Contains(current))
                        assignedWhereMade.UnionWith(ReadsIn(closure).Where(read => locals.ReadBy(read).Any(state.Contains)));
                });
            foreach (var block in cfg.Blocks)
            {
                // A block this pass cannot reach (null) has no read that runs: a `with Sup(): n = 5; raise` reaches its exit
                // by suppression alone, so the read after it is the lenient pass's to judge (#1839).
                if (block == cfg.Entry || MustAssignDataflow.ComputeInSet(
                        block, universe, inSets, outSets, edgeAssigned, honourSuppression) is not { } assigned)
                    continue;
                current = block;
                if (!honourSuppression)
                    reachedStrictly.Add(block);
                walker.Block(block, assigned.ToImmutableHashSet());
            }
        }

        static IReadOnlyList<Violation> Violations(IEnumerable<KeyValuePair<Identifier, TrackedLocal>> reads)
            => reads.Select(static read => new Violation(read.Value, read.Key)).ToList();
    }

    /// <summary>
    /// Judges the names <paramref name="expression"/> itself introduces, where no body holds them: a lambda's body, whose
    /// walrus binds the lambda's own scope, and a value outside every function (a module's or a class's, a default).
    /// </summary>
    public static IReadOnlyList<Violation> AnalyzeOwnNames(Expression expression, SemanticInfo semanticInfo)
    {
        if (!IntroducesInExpression(expression))
            return Array.Empty<Violation>();

        var body = new[] { new ExpressionStatement { Expression = expression } };
        var cfg = new ControlFlowGraphBuilder().Build(body);
        return Analyze(cfg, body, new TrackedLocals(cfg, semanticInfo), semanticInfo).Violations;
    }

    private static bool IntroducesInExpression(Node node)
        => AstHelper.ContainsDescendant(node, static n => n is WalrusExpression or ModifiedArgument { InlineName: not null });

    /// <summary>Every identifier read inside <paramref name="node"/>, at any depth, a further closure included.</summary>
    private static IEnumerable<Identifier> ReadsIn(Node node)
    {
        if (node is Identifier identifier)
            return new[] { identifier };

        var target = StoreTargetOf(node).ToList();
        var children = node.GetChildNodes().Where(child => !target.Contains(child, ReferenceEqualityComparer.Instance));
        return target.SelectMany(ControlFlowGraphBuilder.TargetBaseReads).Concat(children).SelectMany(ReadsIn);
    }

    /// <summary>Every tracked local some node inside <paramref name="node"/> stores, at any depth.</summary>
    private static IEnumerable<TrackedLocal> StoresIn(Node node, TrackedLocals locals)
    {
        var stored = node switch
        {
            VariableDeclaration { InitialValue: not null } declaration => locals.StoredBy(declaration),
            WalrusExpression walrus => locals.StoredBy(walrus),
            ModifiedArgument { Modifier: ParameterModifier.Out } argument => locals.StoredBy(argument),
            _ => StoreTargetOf(node).SelectMany(InitializerCycleValidator.StoreTargetNames).SelectMany(locals.StoredBy),
        };
        return stored.Concat(node.GetChildNodes().SelectMany(child => StoresIn(child, locals)));
    }

    /// <summary>For each block, the locals some call assigns in a block that can run before it, an exception's path included.</summary>
    private static Dictionary<BasicBlock, HashSet<TrackedLocal>> OutStoresBefore(ControlFlowGraph cfg, TrackedLocals locals)
    {
        var calls = cfg.Blocks.ToDictionary(
            static block => block, block => block.EvaluatedNodes.SelectMany(OutArgumentsIn).SelectMany(locals.StoredBy).ToList());
        var before = cfg.Blocks.ToDictionary(static block => block, static _ => new HashSet<TrackedLocal>());
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var block in cfg.Blocks)
            {
                var count = before[block].Count;
                foreach (var predecessor in block.Predecessors.Concat(block.ExceptionPredecessors).Concat(block.SuppressionPredecessors))
                {
                    before[block].UnionWith(before[predecessor]);
                    before[block].UnionWith(calls[predecessor]);
                }
                changed |= before[block].Count != count;
            }
        }
        return before;
    }

    private static IEnumerable<ModifiedArgument> OutArgumentsIn(Node node)
        => node.FindDescendants(static n => n is ModifiedArgument { Modifier: ParameterModifier.Out }).Cast<ModifiedArgument>();

    /// <summary>The expressions <paramref name="node"/> stores to and does not read; an augmented assignment reads its own.</summary>
    private static IEnumerable<Expression> StoreTargetOf(Node node)
        => node is Assignment { Operator: not AssignmentOperator.Assign } ? [] : InitializerCycleValidator.StoreTargetsOf(node);

    /// <summary>
    /// The compile-time truth value of <paramref name="expr"/>, or null when it does not have one.
    /// Recognizes exactly a boolean literal and <c>not</c> applied to one — C# §9.4.4's
    /// definite-assignment rules for <c>?:</c>, <c>&amp;&amp;</c> and <c>||</c> key on the operand
    /// being a <i>constant expression</i>, and those two spellings are what a user writes to mean
    /// "this branch always runs".
    ///
    /// <para>Deliberately not broader. This is a REACHABILITY judgement: widening it to fold
    /// arbitrary constant expressions would make the analysis credit walruses on the strength of a
    /// fold, and a fold that disagrees with the emitter's would refuse a program that runs. The
    /// conservative direction is to return null, which falls back to the general formula.</para>
    /// </summary>
    private static bool? TryGetConstantTruth(Expression expr)
    {
        return AstHelper.UnwrapParenthesized(expr) switch
        {
            BooleanLiteral literal => literal.Value,
            UnaryOp { Operator: UnaryOperator.Not } negation
                => TryGetConstantTruth(negation.Operand) is { } inner ? !inner : null,
            _ => null,
        };
    }

    /// <summary>What holds after either of two states; most expressions store nothing, and the two are one.</summary>
    private static State Meet(State left, State right) => ReferenceEquals(left, right) ? left : left.Intersect(right);

    /// <summary>The state after an expression, for each of its truth values.</summary>
    private readonly record struct Outcome(State WhenTrue, State WhenFalse)
    {
        /// <summary>The state after the expression whatever its value is.</summary>
        internal State Either => ReferenceEquals(WhenTrue, WhenFalse) ? WhenTrue : Meet(WhenTrue, WhenFalse);

        public static implicit operator Outcome(State state) => new(state, state);
    }

    /// <summary>
    /// The walk: given the state a node starts with, gives the state it leaves, and calls <paramref name="onRead"/> and
    /// <paramref name="onClosure"/> with the state each read and each closure meets.
    /// </summary>
    private sealed class Walker(TrackedLocals locals, Action<Identifier, State> onRead, Action<Node, State> onClosure)
    {
        internal Outcome Block(BasicBlock block, State state)
        {
            foreach (var entry in block.EntryExpressions)
                state = entry is Pattern pattern ? Matched(pattern, state) : Condition((Expression)entry, state).WhenTrue;

            var definitions = block.Definitions.GetEnumerator();
            var pending = definitions.MoveNext();
            for (var index = 0; index <= block.Statements.Count; index++)
            {
                for (; pending && definitions.Current.Index == index; pending = definitions.MoveNext())
                    onClosure(definitions.Current.Definition, state);
                if (index < block.Statements.Count)
                    state = Statement(block.Statements[index], state);
            }

            foreach (var expression in block.Expressions)
                state = Value(expression, state);
            return block.Terminator is ConditionalBranchTerminator branch ? Condition(branch.Condition, state) : state;
        }

        private State Statement(Statement statement, State state)
        {
            switch (statement)
            {
                case Assignment { Operator: AssignmentOperator.Assign } assignment:
                    // An unpacking evaluates its value first, then stores each target in turn: `i, xs[i] = t` stores at the
                    // new `i`. `a[i] = v` evaluates `i` before or after `v`, as `v` is an expression in C# or statements
                    // ahead of it, so neither counts on what the other assigns.
                    var before = state;
                    state = Value(assignment.Value, state);
                    var unpacks = AstHelper.UnwrapParenthesized(assignment.Target) is TupleLiteral;
                    foreach (var target in InitializerCycleValidator.StoreTargetLeaves(assignment.Target))
                    {
                        var reads = ControlFlowGraphBuilder.TargetBaseReads(target).Aggregate(unpacks ? state : before, (seen, read) => Value(read, seen));
                        state = state.Union(reads);
                        if (target is Identifier name)
                            state = state.Union(locals.StoredBy(name));
                    }
                    return state;

                case Assignment { Operator: AssignmentOperator.NullCoalesceAssign } assignment:
                    // The value runs only when the target is absent.
                    state = Value(assignment.Target, state);
                    Value(assignment.Value, state);
                    return state;

                case Assignment augmented:
                    return Value(augmented.Value, Value(augmented.Target, state));

                case VariableDeclaration { InitialValue: { } value } declaration:
                    return Value(value, state).Union(locals.StoredBy(declaration));

                case AssertStatement assertion:
                    var test = Condition(assertion.Test, state);
                    if (assertion.Message != null)
                        Value(assertion.Message, test.WhenFalse);
                    return test.WhenTrue;

                default:
                    return Children(statement, state);
            }
        }

        /// <summary>The state after <paramref name="expression"/>, whatever its value is.</summary>
        private State Value(Expression expression, State state) => Condition(expression, state).Either;

        /// <summary>
        /// The state after <paramref name="expression"/>, for each truth value. Every expression kind that may skip one of
        /// its parts has an arm; every other evaluates its parts in order.
        /// </summary>
        private Outcome Condition(Expression expression, State state)
        {
            switch (expression)
            {
                case Identifier identifier:
                    onRead(identifier, state);
                    return state;

                case Parenthesized parenthesized:
                    return Condition(parenthesized.Expression, state);

                case LambdaExpression lambda:
                    foreach (var parameter in lambda.Parameters)
                    {
                        if (parameter is { DefaultValue: { } value, IsLateBound: false })
                            state = Value(value, state);
                    }
                    onClosure(lambda, state);
                    return state;

                case WalrusExpression walrus:
                    return Value(walrus.Value, state).Union(locals.StoredBy(walrus));

                case ModifiedArgument { Modifier: ParameterModifier.Out, Argument: Identifier }:
                    // Neither a read nor, until the call returns, a store.
                    return state;

                case FunctionCall call:
                    return Call(call, state);

                case BinaryOp { Operator: BinaryOperator.And } and:
                    {
                        var left = Condition(and.Left, state);
                        var right = Condition(and.Right, left.WhenTrue);
                        return TryGetConstantTruth(and.Left) switch
                        {
                            true => right,
                            false => left.WhenFalse,
                            null => new Outcome(right.WhenTrue, Meet(left.WhenFalse, right.WhenFalse)),
                        };
                    }

                case BinaryOp { Operator: BinaryOperator.Or } or:
                    {
                        var left = Condition(or.Left, state);
                        var right = Condition(or.Right, left.WhenFalse);
                        return TryGetConstantTruth(or.Left) switch
                        {
                            true => left.WhenTrue,
                            false => right,
                            null => new Outcome(Meet(left.WhenTrue, right.WhenTrue), right.WhenFalse),
                        };
                    }

                case BinaryOp { Operator: BinaryOperator.NullCoalesce } coalesce:
                    state = Value(coalesce.Left, state);
                    Value(coalesce.Right, state);
                    return state;

                case UnaryOp { Operator: UnaryOperator.Not } negation:
                    {
                        var operand = Condition(negation.Operand, state);
                        return new Outcome(operand.WhenFalse, operand.WhenTrue);
                    }

                case ConditionalExpression conditional:
                    {
                        var test = Condition(conditional.Test, state);
                        var then = Condition(conditional.ThenValue, test.WhenTrue);
                        var otherwise = Condition(conditional.ElseValue, test.WhenFalse);
                        return TryGetConstantTruth(conditional.Test) switch
                        {
                            true => then,
                            false => otherwise,
                            null => new Outcome(
                                Meet(then.WhenTrue, otherwise.WhenTrue), Meet(then.WhenFalse, otherwise.WhenFalse)),
                        };
                    }

                case ComparisonChain chain:
                    {
                        // `a < b < c` evaluates `c` only when `a < b` holds.
                        var always = state;
                        for (var i = 0; i < chain.Operands.Length; i++)
                        {
                            state = Value(chain.Operands[i], state);
                            if (i <= 1)
                                always = state;
                        }
                        return new Outcome(state, always);
                    }

                case ListComprehension comprehension:
                    return Comprehension(comprehension.Clauses, state, comprehension.Element);
                case SetComprehension comprehension:
                    return Comprehension(comprehension.Clauses, state, comprehension.Element);
                case GeneratorExpression comprehension:
                    return Comprehension(comprehension.Clauses, state, comprehension.Element);
                case DictComprehension comprehension:
                    return Comprehension(comprehension.Clauses, state, comprehension.Key, comprehension.Value);
                case DictSpreadComprehension comprehension:
                    return Comprehension(comprehension.Clauses, state, comprehension.Spread);

                case MatchExpression match:
                    {
                        state = Value(match.Scrutinee, state);
                        State? after = null;
                        foreach (var arm in match.Arms)
                        {
                            var entered = Matched(arm.Pattern, state);
                            if (arm.Guard != null)
                                entered = Condition(arm.Guard, entered).WhenTrue;
                            var left = Value(arm.Result, entered);
                            after = after == null ? left : Meet(after, left);
                        }
                        return after ?? state;
                    }

                case TryExpression attempt:
                    // The exception it catches may come before any store.
                    Value(attempt.Operand, state);
                    return state;

                default:
                    return Children(expression, state);
            }
        }

        /// <summary>
        /// A call writes its <c>out</c> arguments when it returns, after every argument is evaluated, so
        /// <c>f(out x, x)</c> reads <c>x</c> before the store.
        /// </summary>
        private State Call(FunctionCall call, State state)
        {
            if (AstHelper.UnwrapParenthesized(call.Function) is MemberAccess { IsNullConditional: true } member)
            {
                // `o?.m(args)` evaluates no argument, and calls nothing, when `o` is absent.
                state = Value(member.Object, state);
                Arguments(state);
                return state;
            }

            return Arguments(Value(call.Function, state)).Union(
                call.Arguments.Concat(call.KeywordArguments.Select(static keyword => keyword.Value))
                    .OfType<ModifiedArgument>()
                    .Where(static argument => argument.Modifier == ParameterModifier.Out)
                    .SelectMany(locals.StoredBy));

            State Arguments(State entered)
            {
                foreach (var child in call.GetChildNodes())
                {
                    if (!ReferenceEquals(child, call.Function))
                        entered = Any(child, entered);
                }
                return entered;
            }
        }

        /// <summary>Everything but the first iterable runs once per item, so not at all over an empty one.</summary>
        private State Comprehension(
            ImmutableArray<ComprehensionClause> clauses, State state, params Expression[] elements)
        {
            State? after = null;
            foreach (var clause in clauses)
            {
                if (clause is ForClause iteration)
                {
                    state = Value(iteration.Iterator, state);
                    after ??= state;
                    foreach (var read in ControlFlowGraphBuilder.TargetBaseReads(iteration.Target))
                        state = Value(read, state);
                }
                else if (clause is IfClause filter)
                {
                    state = Condition(filter.Condition, state).WhenTrue;
                }
            }
            foreach (var element in elements)
                state = Value(element, state);
            return after ?? state;
        }

        /// <summary>The state when <paramref name="pattern"/> matches; a name it captures is a binding of its own.</summary>
        private State Matched(Node pattern, State state)
        {
            switch (pattern)
            {
                case BindingPattern:
                    return state;

                case AsPattern named:
                    return Matched(named.Inner, state);

                case GuardPattern guarded:
                    return Condition(guarded.Guard, Matched(guarded.Inner, state)).WhenTrue;

                case OrPattern alternatives:
                    return alternatives.Alternatives.Select(alternative => Matched(alternative, state)).Aggregate(Meet);

                case Expression value:
                    return Value(value, state);

                default:
                    return pattern.GetChildNodes().Aggregate(state, (matched, part) => Matched(part, matched));
            }
        }

        private State Children(Node node, State state)
        {
            foreach (var child in node.GetChildNodes())
                state = Any(child, state);
            return state;
        }

        private State Any(Node node, State state)
            => node is Expression expression ? Value(expression, state) : Children(node, state);
    }
}
