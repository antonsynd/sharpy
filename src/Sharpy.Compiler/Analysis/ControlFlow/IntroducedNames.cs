using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Validation;

namespace Sharpy.Compiler.Analysis.ControlFlow;

/// <summary>
/// Tells apart the bindings that share a spelling in one function: which declaration, walrus, loop, <c>with</c> target,
/// handler, pattern or parameter a use of a name means. The narrowing facts need it before the checker resolves a symbol.
/// A name a statement introduces lives to the end of its block, one in a statement's header to the end of that statement,
/// and one in a comprehension, a lambda or a <c>match</c> expression in that expression.
/// </summary>
/// <remarks>
/// A parameter of the function, and a name a bare store makes, has no introduction here: it counts as the binding in view.
/// </remarks>
internal sealed class IntroducedNames
{
    private readonly Dictionary<Node, object> _introductions = new(ReferenceEqualityComparer.Instance);

    internal IntroducedNames(IReadOnlyList<Statement> body)
        => Statements(body, Scope.Empty);

    /// <summary>
    /// The syntax that introduced the binding <paramref name="use"/>, an identifier or a walrus, reads or stores; null when
    /// none did.
    /// </summary>
    internal object? Of(Node use) => _introductions.GetValueOrDefault(use);

    /// <summary>The names in view, each with the syntax that introduced it.</summary>
    private readonly record struct Scope(ImmutableDictionary<string, object> Names)
    {
        public static Scope Empty => new(ImmutableDictionary<string, object>.Empty);

        public Scope With(string name, object introduction) => new(Names.SetItem(name, introduction));

        public Scope With(IEnumerable<Identifier> names, object introduction)
            => names.Aggregate(this, (scope, name) => scope.With(name.Name, introduction));
    }

    private void Record(Node use, string name, Scope names)
    {
        if (names.Names.TryGetValue(name, out var introduction))
            _introductions[use] = introduction;
    }

    /// <summary>
    /// The names in view once <paramref name="target"/> has introduced its own, for <paramref name="introduction"/>: its
    /// parts are stored in turn, so the <c>i</c> of <c>for xs[i], i in pairs</c> is the one before it.
    /// </summary>
    private Scope Introduce(Expression target, object introduction, Scope names)
        => InitializerCycleValidator.StoreTargetLeaves(target).Aggregate(names, (inView, leaf)
            => After(leaf, leaf is Identifier name ? inView.With(name.Name, introduction) : inView));

    private void Statements(IEnumerable<Statement> statements, Scope names)
    {
        foreach (var statement in statements)
            names = After(statement, names);
    }

    /// <summary>The names in view after <paramref name="node"/>, in the block or the expression that holds it.</summary>
    private Scope After(Node node, Scope names)
    {
        switch (node)
        {
            case Identifier identifier:
                Record(identifier, identifier.Name, names);
                return names;

            case WalrusExpression walrus:
                names = After(walrus.Value, names);
                if (walrus.Introducer != Introducer.None)
                    names = names.With(walrus.Target, walrus);
                Record(walrus, walrus.Target, names);
                return names;

            case ModifiedArgument { Introducer: not Introducer.None, InlineName: { } inline } argument:
                return After(argument.Argument, names.With(inline, argument));

            case VariableDeclaration declaration:
                if (declaration.InitialValue != null)
                    names = After(declaration.InitialValue, names);
                return names.With(declaration.Name, declaration);

            case Assignment { Introducer: not Introducer.None } assignment:
                return Introduce(assignment.Target, assignment, After(assignment.Value, names));

            case Assignment assignment:
                return After(assignment.Target, After(assignment.Value, names));

            case ConditionalExpression conditional:
                return After(conditional.ElseValue, After(conditional.ThenValue, After(conditional.Test, names)));

            case IfStatement conditional:
                {
                    var header = After(conditional.Test, names);
                    Statements(conditional.ThenBody, header);
                    foreach (var elif in conditional.ElifClauses)
                    {
                        header = After(elif.Test, header);
                        Statements(elif.Body, header);
                    }
                    Statements(conditional.ElseBody, header);
                    return names;
                }

            case TryStatement attempt:
                Statements(attempt.Body, names);
                foreach (var handler in attempt.Handlers)
                {
                    var header = handler.Name == null ? names : names.With(handler.Name, handler);
                    Statements(handler.Body, handler.Filter == null ? header : After(handler.Filter, header));
                }
                Statements(attempt.ElseBody, names);
                Statements(attempt.FinallyBody, names);
                return names;

            case MatchStatement match:
                {
                    var header = After(match.Scrutinee, names);
                    foreach (var arm in match.Cases)
                        Statements(arm.Body, ArmHeader(arm.Pattern, arm.Guard, header));
                    return names;
                }

            case MatchExpression match:
                {
                    var header = After(match.Scrutinee, names);
                    foreach (var arm in match.Arms)
                        After(arm.Result, ArmHeader(arm.Pattern, arm.Guard, header));
                    return names;
                }

            case ListComprehension comprehension:
                return Comprehension(comprehension.Clauses, names, comprehension.Element);
            case SetComprehension comprehension:
                return Comprehension(comprehension.Clauses, names, comprehension.Element);
            case GeneratorExpression comprehension:
                return Comprehension(comprehension.Clauses, names, comprehension.Element);
            case DictComprehension comprehension:
                return Comprehension(comprehension.Clauses, names, comprehension.Key, comprehension.Value);
            case DictSpreadComprehension comprehension:
                return Comprehension(comprehension.Clauses, names, comprehension.Spread);

            case LambdaExpression lambda:
                {
                    var inner = names;
                    foreach (var parameter in lambda.Parameters)
                    {
                        if (parameter.DefaultValue != null)
                            After(parameter.DefaultValue, names);
                        inner = inner.With(parameter.Name, lambda);
                    }
                    After(lambda.Body, inner);
                    return names;
                }

            case DeferStatement deferred:
                Statements(deferred.Body, names);
                return names;

            case WithStatement with:
                {
                    var header = names;
                    foreach (var item in with.Items)
                    {
                        header = After(item.ContextExpression, header);
                        if (item.Target != null)
                            header = Introduce(item.Target, item, header);
                    }
                    Statements(with.Body, header);
                    return names;
                }

            case FunctionDef function:
                return names.With(function.Name, function);

            case ClassDef or StructDef or InterfaceDef:
                // A body of its own, with facts of its own.
                return names;

            case WhileStatement loop:
                {
                    var header = After(loop.Test, names);
                    Statements(loop.Body, header);
                    Statements(loop.ElseBody, header);
                    return names;
                }

            case ForStatement loop:
                {
                    // The target is the body's: the `else` reads the names outside.
                    var header = After(loop.Iterator, names);
                    Statements(loop.Body, Introduce(loop.Target, loop, header));
                    Statements(loop.ElseBody, header);
                    return names;
                }

            default:
                return node.GetChildNodes().Aggregate(names, (inner, child) => After(child, inner));
        }
    }

    private Scope ArmHeader(Pattern pattern, Expression? guard, Scope names)
    {
        // One name for the arm, whichever alternative of an `|` captured it.
        names = After(pattern, names.With(ControlFlowGraphBuilder.CapturedNames(pattern), pattern));
        return guard == null ? names : After(guard, names);
    }

    private Scope Comprehension(
        ImmutableArray<ComprehensionClause> clauses, Scope names, params Expression[] elements)
    {
        var inner = names;
        foreach (var clause in clauses)
        {
            inner = clause is ForClause loop
                ? Introduce(loop.Target, loop, After(loop.Iterator, inner))
                : After(clause, inner);
        }
        foreach (var element in elements)
            inner = After(element, inner);
        return names;
    }
}
