using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Tests.Infrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Analysis.ControlFlow;

/// <summary>
/// Ties the switches of <c>DefiniteAssignmentAnalysis</c> and <c>TrackedLocals</c> to the AST. Their default arm evaluates
/// every part of a node in order, so a new expression kind that may skip a part would have the skipped part's store credited
/// (C# CS0165 behind SPY0908), and a new node kind that stores would have its store lost (SPY0600 on a legal program).
/// The behaviour of each arm is a cell of <c>KeywordBindingMatrixTests</c> and <c>DefiniteAssignmentMatrixTests</c>; the lists
/// here are literals, so they do not move with the source.
/// </summary>
public class DefiniteAssignmentRosterTests
{
    private const string AnalysisFile = "src/Sharpy.Compiler/Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs";
    private const string LocalsFile = "src/Sharpy.Compiler/Analysis/ControlFlow/TrackedLocals.cs";
    private const string TargetsFile = "src/Sharpy.Compiler/Semantic/Validation/InitializerCycleValidator.cs";

    /// <summary>The expression kinds with an order or a condition of their own.</summary>
    private static readonly HashSet<string> ExpressionArms = new()
    {
        // reads, stores, and what does neither where it stands
        nameof(Identifier), nameof(WalrusExpression), nameof(ModifiedArgument), nameof(FunctionCall), nameof(LambdaExpression),
        // may skip a part: `and`, `or`, `??`, the conditional expression, a chain's later links, a comprehension's items,
        // the arms not taken, what a caught exception cut short
        nameof(BinaryOp), nameof(ConditionalExpression), nameof(ComparisonChain), nameof(ListComprehension),
        nameof(SetComprehension), nameof(DictComprehension), nameof(DictSpreadComprehension), nameof(GeneratorExpression),
        nameof(MatchExpression), nameof(TryExpression),
        // hands its operand's two states on
        nameof(UnaryOp), nameof(Parenthesized),
    };

    /// <summary>The expression kinds that evaluate every part, in order: the default arm's.</summary>
    private static readonly HashSet<string> EvaluatedInOrder = new()
    {
        nameof(AwaitExpression), nameof(BooleanLiteral), nameof(BytesLiteralExpression), nameof(DictLiteral),
        nameof(EllipsisLiteral), nameof(FStringLiteral), nameof(FloatLiteral), nameof(IndexAccess), nameof(IntegerLiteral),
        nameof(ListLiteral), nameof(MaybeExpression), nameof(MemberAccess), nameof(MultiAxisAccess), nameof(NoneLiteral),
        nameof(QuestionMarkExpression), nameof(SetLiteral), nameof(SliceAccess), nameof(SpreadElement),
        nameof(StarExpression), nameof(StringLiteral), nameof(SuperExpression), nameof(TStringLiteral), nameof(TupleLiteral),
        nameof(TypeCheck), nameof(TypeCoercion),
    };

    [Fact]
    public void EveryExpressionKind_IsAnArmOrEvaluatedInOrder()
    {
        var arms = SwitchArmScan.CaseTypeNames(AnalysisFile, "Condition");
        Same(ExpressionArms, arms, "the arms of Condition");

        var kinds = typeof(Expression).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Expression)) && !t.IsAbstract)
            .Select(t => t.Name);
        Same(ExpressionArms.Concat(EvaluatedInOrder), kinds,
            "the expression kinds (a new one that may skip a part needs an arm; one that evaluates all joins EvaluatedInOrder)");
    }

    [Theory]
    [InlineData(AnalysisFile, "Statement", nameof(Assignment), nameof(VariableDeclaration), nameof(AssertStatement))]
    [InlineData(AnalysisFile, "Matched", nameof(BindingPattern), nameof(AsPattern), nameof(GuardPattern), nameof(OrPattern), nameof(Expression))]
    [InlineData(AnalysisFile, "StoresIn", nameof(VariableDeclaration), nameof(WalrusExpression), nameof(ModifiedArgument))]
    [InlineData(TargetsFile, "StoreTargetsOf", nameof(Assignment), nameof(ForStatement), nameof(ForClause), nameof(WithStatement),
        nameof(ModifiedArgument))]
    [InlineData(LocalsFile, "TrackIn", nameof(FunctionDef), nameof(LambdaExpression), nameof(VariableDeclaration),
        nameof(WalrusExpression), nameof(ModifiedArgument))]
    public void StoreSwitches_HaveTheArmsListed(string file, string method, params string[] expected)
        => Same(expected, SwitchArmScan.CaseTypeNames(file, method), $"the arms of {method}");

    /// <summary>The node kinds with a store target are the ones <c>StoreTargetsOf</c> names, beside a <c>with</c>, whose items
    /// hold its targets, and an <c>out</c> operand.</summary>
    [Fact]
    public void EveryNodeKindWithATarget_IsAStore()
    {
        var withTarget = typeof(Node).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Node)) && !t.IsAbstract && t.GetProperty("Target")?.PropertyType == typeof(Expression))
            .Select(t => t.Name);
        Same(withTarget.Append(nameof(WithStatement)).Append(nameof(ModifiedArgument)), SwitchArmScan.CaseTypeNames(TargetsFile, "StoreTargetsOf"),
            "the node kinds with a `Target`");
    }

    private static void Same(IEnumerable<string> expected, IEnumerable<string> actual, string what)
    {
        var (missing, extra) = (expected.Except(actual).Order().ToList(), actual.Except(expected).Order().ToList());
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"{what} differ from the roster.\n  Missing: {string.Join(", ", missing)}\n  Extra: {string.Join(", ", extra)}");
    }
}
