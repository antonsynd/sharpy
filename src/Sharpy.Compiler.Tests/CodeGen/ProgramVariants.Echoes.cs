using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// Echoes: a valid program with one more read of a name that a statement tests or binds, put where the test no longer
/// holds, or holds again. The checker keeps its narrowings and scopes in fields that no store holds; what a merge
/// leaks or loses there is seen only if a later node reads the name, and then in the type of that node.
/// </summary>
internal sealed partial class ProgramVariants
{
    /// <summary>A name the statement tests or binds, and what it does with it.</summary>
    private readonly record struct Heard(string Text, string How);

    /// <summary>A body with its own scope: a function, a method, an accessor.</summary>
    private sealed record Around(Statement Member, string Kind, bool IsInType, ImmutableArray<Parameter> Parameters);

    private const int MostNames = 4;

    /// <summary>At most one echo per cell; none of a program that does not parse.</summary>
    internal static IEnumerable<Variant> Echoes(string source, string name)
    {
        if (source.Contains('\r') || new CompilerApi().Parse(source) is not { Success: true, Ast: { } module })
            return [];
        var made = new ProgramVariants(source, place => Fnv(name + "|" + place));
        made.EchoIn(module.Body, null, null, isType: false);
        return made._best.Select(b => new Variant(b.Key, b.Value.Rank, b.Value.Edits));
    }

    private void EchoIn(ImmutableArray<Statement> suite, Statement? outer, Around? around, bool isType)
    {
        foreach (var statement in suite)
        {
            if (around is not null)
                EchoesOf(statement, outer, around);
            var (body, parameters) = statement switch
            {
                FunctionDef f => (f.Body, f.Parameters),
                PropertyDef p => (p.Body, p.Parameters),
                EventDef e => (e.Body, e.Parameters),
                _ => (ImmutableArray<Statement>.Empty, ImmutableArray<Parameter>.Empty),
            };
            if (!body.IsDefaultOrEmpty)
                EchoIn(body, null, new Around(statement, KindOf(statement, isType), isType, parameters), isType: false);
            else if (statement is ClassDef or StructDef or InterfaceDef)
                EchoIn(BodyOf(statement), null, null, isType: true);
            else
            {
                foreach (var (_, inner) in SuitesOf(statement))
                    EchoIn(inner, statement, around, isType: false);
            }
        }
    }

    private static string KindOf(Statement member, bool isInType) =>
        member is PropertyDef or EventDef ? "accessor" : isInType ? "method" : "function";

    private void EchoesOf(Statement statement, Statement? outer, Around around)
    {
        if (statement is FunctionDef or ClassDef or StructDef or InterfaceDef || LastLine(statement) < FirstLine(statement)
            || IndentOf(statement.LineStart) != statement.ColumnStart - 1)
            return;
        var names = new List<Heard>();
        Listen(statement, "", names);
        var kind = $"{statement.GetType().Name}{Ending(statement)}";
        foreach (var (text, how) in names.Distinct().Take(MostNames))
        {
            var cell = $"{how} in {kind}";
            var read = $"{New}1 = {text}";
            Put($"{cell}, read behind it", LastLine(statement) + 1, statement.ColumnStart - 1, read);
            Put($"{cell}, read behind it in a lambda", LastLine(statement) + 1, statement.ColumnStart - 1, $"{New}1 = lambda: {text}");
            if (outer is not null)
                Put($"{cell}, read behind the {outer.GetType().Name} around it", LastLine(outer) + 1, outer.ColumnStart - 1, read);
            foreach (var (slot, suite) in SuitesOf(statement))
            {
                Put($"{cell}, read first in its {slot}", FirstLine(suite[0]), suite[0].ColumnStart - 1, read);
                if (Ending(suite).Length == 0)
                    Put($"{cell}, read last in its {slot}", LastLine(suite[^1]) + 1, suite[0].ColumnStart - 1, read);
            }

            NextMember($"{cell}, read in the member behind its {around.Kind}", around, text);
        }

        EchoesInside(statement);
    }

    /// <summary>
    /// Reads where an expression's own test holds: the right operand of <c>and</c> and <c>or</c>, and the branches of a
    /// conditional. A lambda there must not see the test, as it may run later.
    /// </summary>
    private void EchoesInside(object node)
    {
        if (node is BinaryOp { Operator: BinaryOperator.And or BinaryOperator.Or, Right.Span: { } right } both)
        {
            foreach (var (text, how) in NamesIn(both.Left))
            {
                var cell = $"{how} left of {both.Operator}, read right of it";
                Offer(cell, (right.Start, 0, $"len([{text}]) > 0 and "));
                Offer($"{cell} in a lambda", (right.Start, 0, $"len([lambda: {text}]) > 0 and "));
            }
        }
        else if (node is ConditionalExpression choice)
        {
            foreach (var (text, how) in NamesIn(choice.Test))
            {
                foreach (var (slot, branch) in new[] { ("then", choice.ThenValue), ("else", choice.ElseValue) })
                {
                    if (branch.Span is not { } span)
                        continue;
                    var cell = $"{how} in a conditional, read in its {slot} branch";
                    Offer(cell, (span.Start, span.Length, $"({Text(span)} if len([{text}]) > 0 else {Text(span)})"));
                    Offer($"{cell} in a lambda", (span.Start, span.Length, $"({Text(span)} if len([lambda: {text}]) > 0 else {Text(span)})"));
                }
            }
        }

        foreach (var child in ExpressionsIn(node))
            EchoesInside(child);
    }

    private IEnumerable<Heard> NamesIn(Expression test)
    {
        var names = new List<Heard>();
        Listen(test, "tested", names);
        return names.Distinct().Take(MostNames);
    }

    /// <summary>The children of a node but the statements: those of a suite have echoes of their own.</summary>
    private static IEnumerable<object> ExpressionsIn(object node) => SemanticFactShapes.SlotsOf(node.GetType())
        .Select(slot => slot.Read(node)).OfType<object>().Where(value => value is not ImmutableArray<Statement>)
        .SelectMany(ChildrenIn).Where(child => child is not Statement);

    /// <summary>
    /// A member of the same shape behind the one the name is tested in. Only a member whose body is checked without a
    /// scope of its own hears what an earlier one left, so an accessor is followed by an accessor.
    /// </summary>
    private void NextMember(string cell, Around around, string text)
    {
        var parameters = around.Parameters.IsDefaultOrEmpty || around.Parameters.Any(p => p.Span is null) ? ""
            : _source[around.Parameters[0].Span!.Value.Start..around.Parameters[^1].Span!.Value.End];
        var behind = around.Kind == "accessor"
            ? $"property get {New}2(self) -> int:\n    {New}1 = {text}\n    return 1"
            : $"def {New}2({parameters}) -> int:\n    {New}1 = {text}\n    return 1";
        Put(cell, LastLine(around.Member) + 1, around.Member.ColumnStart - 1, behind);
    }

    private void Put(string cell, int line, int indent, string text)
    {
        var at = LineStart(line);
        if (at == 0 || (at < _source.Length && _source[at - 1] != '\n'))
            return;
        Offer(cell, (at, 0, EndsLine(_source[..at]) + Indented(text, indent)));
    }

    /// <summary>The suites of a compound statement that stand on lines of their own.</summary>
    private IEnumerable<(string Slot, ImmutableArray<Statement> Suite)> SuitesOf(Statement statement)
    {
        IEnumerable<(string, ImmutableArray<Statement>)> all = statement switch
        {
            IfStatement s => [("body", s.ThenBody), .. s.ElifClauses.Select(e => ("elif", e.Body)), ("else", s.ElseBody)],
            WhileStatement s => [("body", s.Body), ("else", s.ElseBody)],
            ForStatement s => [("body", s.Body), ("else", s.ElseBody)],
            TryStatement s => [("body", s.Body), .. s.Handlers.Select(h => ("handler", h.Body)), ("else", s.ElseBody), ("finally", s.FinallyBody)],
            WithStatement s => [("body", s.Body)],
            MatchStatement s => s.Cases.Select((c, i) => (i == 0 ? "first case" : "later case", c.Body)),
            _ => [],
        };
        return all.Where(s => !s.Item2.IsDefaultOrEmpty && s.Item2.All(i => IndentOf(i.LineStart) == i.ColumnStart - 1));
    }

    private static string Ending(Statement statement) => statement switch
    {
        IfStatement s => Ending(s.ThenBody) + (s.ElseBody.IsDefaultOrEmpty ? "" : " with an else"),
        WhileStatement s => Ending(s.Body),
        ForStatement s => Ending(s.Body),
        _ => "",
    };

    private static string Ending(ImmutableArray<Statement> suite) =>
        suite.IsDefaultOrEmpty ? "" : suite[^1] is ReturnStatement or BreakStatement or ContinueStatement or RaiseStatement ? " that leaves" : "";

    /// <summary>
    /// Collects the names that a test may narrow, and those that a lambda, a comprehension, a loop, a pattern or a
    /// handler binds. The statement's own suites are left out: their statements have echoes of their own.
    /// </summary>
    private void Listen(object node, string how, List<Heard> names)
    {
        switch (node)
        {
            case IfStatement or WhileStatement or AssertStatement:
                how = "tested";
                break;
            case ConditionalExpression:
                how = "tested in a conditional";
                break;
            case BinaryOp { Operator: BinaryOperator.And or BinaryOperator.Or }:
                how = "tested in and/or";
                break;
            case UnaryOp { Operator: UnaryOperator.Not }:
                how = "tested under not";
                break;
            case MatchStatement s:
                Hear(s.Scrutinee, "matched");
                break;
            case MatchExpression e:
                Hear(e.Scrutinee, "matched in an expression");
                break;
            case BinaryOp { Operator: BinaryOperator.Is or BinaryOperator.IsNot or BinaryOperator.Equal or BinaryOperator.NotEqual } test when how.Length > 0:
                Hear(test.Left, $"{how} by {test.Operator}");
                Hear(test.Right, $"{how} by {test.Operator}");
                break;
            case TypeCheck test:
                Hear(test.Value, $"{(how.Length > 0 ? how : "used")} by type");
                break;
            case FunctionCall { Function: Identifier { Name: "isinstance" }, Arguments: [var tested, ..] }:
                Hear(tested, $"{(how.Length > 0 ? how : "used")} by isinstance");
                break;
            case Identifier or MemberAccess or IndexAccess when how.Length > 0:
                Hear((Expression)node, how + " alone");
                return;
            case WalrusExpression walrus:
                names.Add(new Heard(walrus.Target, "bound by :="));
                break;
            case LambdaExpression lambda:
                names.AddRange(lambda.Parameters.Select(p => new Heard(p.Name, "bound by a lambda")));
                how = "";
                break;
            case ForClause clause:
                Hear(clause.Target, "bound by a comprehension");
                break;
            case ForStatement loop:
                Hear(loop.Target, "bound by for");
                break;
            case ExceptHandler { Name: { Length: > 0 } caught }:
                names.Add(new Heard(caught, "bound by except"));
                break;
            case WithItem { Target: { } entered }:
                Hear(entered, "bound by with");
                break;
            case BindingPattern pattern:
                names.Add(new Heard(pattern.Name.Name, "bound by a pattern"));
                break;
            case AsPattern pattern:
                names.Add(new Heard(pattern.Name.Name, "bound by as"));
                break;
        }

        // A call's own arguments are no tests, whatever stands around the call.
        if (node is FunctionCall)
            how = "";
        foreach (var child in ExpressionsIn(node))
            Listen(child, how, names);

        void Hear(Expression expression, string what)
        {
            if (expression is Parenthesized { Expression: var inner })
                Hear(inner, what);
            else if (IsPath(expression) && expression.Span is { } span)
                names.Add(new Heard(Text(span), what + (expression is Identifier ? "" : expression is MemberAccess ? " (a member)" : " (an item)")));
        }
    }

    private static bool IsPath(Expression expression) => expression switch
    {
        Identifier => true,
        MemberAccess { IsNullConditional: false } member => IsPath(member.Object),
        IndexAccess { Index: IntegerLiteral or StringLiteral } item => IsPath(item.Object),
        _ => false,
    };
}
