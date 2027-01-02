using System.Collections.Immutable;
using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Xunit;
using LexerNs = Sharpy.Compiler.Lexer;
using ParserNs = Sharpy.Compiler.Parser;

namespace Sharpy.Compiler.Tests.Parser;

/// <summary>
/// P21a (#1974): <c>let</c> is a keyword, and <c>let &lt;target&gt;[: T] = e</c> /
/// <c>out let x[: T]</c> parse to the existing store nodes carrying <c>Introducer</c> — never to a new
/// node (Design Decision 1). The matrix is spelling × asserted AST shape (node type, <c>Introducer</c>,
/// canonical target, statement position at the <c>let</c> token, name position at the name), and
/// every other <c>let</c> spelling × asserted diagnostic code and <c>@line:col</c>.
///
/// <para>The parser is the one construction site: every statement dispatcher (plain, <c>@suppress</c>,
/// inline <c>defer</c>, keyword-qualifier, <c>try</c>/<c>maybe</c> expression) ends in
/// <c>ParseSimpleStatement</c>, so the <c>@suppress</c> and <c>defer</c> spellings below are the
/// proof that no dispatcher needed its own arm.</para>
/// </summary>
public class LetStatementParserTests
{
    private static (Module Module, ImmutableArray<CompilerDiagnostic> Errors) ParseWithErrors(string source)
    {
        var lexer = new LexerNs.Lexer(source);
        var tokens = lexer.TokenizeAll();
        lexer.Diagnostics.HasErrors.Should().BeFalse("the source must lex cleanly: " + source);
        var parser = new ParserNs.Parser(tokens);
        var module = parser.ParseModule();
        return (module, parser.Diagnostics.GetErrors().ToImmutableArray());
    }

    private static Module ParseClean(string source)
    {
        var (module, errors) = ParseWithErrors(source);
        errors.Should().BeEmpty("the source must parse: " + string.Join(" | ", errors.Select(e => $"{e.Code} {e.Message} @{e.Line}:{e.Column}")));
        AstValidator.ValidateTree(module);
        return module;
    }

    private static Statement Only(Module module)
    {
        module.Body.Should().ContainSingle();
        return module.Body[0];
    }

    private static void AssertAt(Node node, int line, int column)
    {
        node.LineStart.Should().Be(line);
        node.ColumnStart.Should().Be(column);
    }

    private static Identifier AssertName(Expression expr, string name, int line, int column)
    {
        var id = expr.Should().BeOfType<Identifier>().Subject;
        id.Name.Should().Be(name);
        AssertAt(id, line, column);
        return id;
    }

    #region Spelling × AST shape

    [Fact]
    public void LetName_IsAnAssignmentWithIntroducer_AtTheLetToken()
    {
        var assign = Only(ParseClean("let x = 5\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        assign.Operator.Should().Be(AssignmentOperator.Assign);
        AssertAt(assign, 1, 1);
        AssertName(assign.Target, "x", 1, 5);
        assign.Value.Should().BeOfType<IntegerLiteral>();
    }

    [Fact]
    public void KeywordlessName_IsNotLet_Control()
    {
        // Positive control for every Introducer assertion in this class: the same store without the
        // keyword parses to the same node with the flag clear, starting at the target.
        var assign = Only(ParseClean("x = 5\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.None);
        AssertAt(assign, 1, 1);
        AssertName(assign.Target, "x", 1, 1);

        var decl = Only(ParseClean("x: int = 5\n")).Should().BeOfType<VariableDeclaration>().Subject;
        decl.Introducer.Should().Be(Introducer.None);
    }

    [Fact]
    public void LetAnnotated_IsAVariableDeclarationWithIntroducer_NamePositionAtTheName()
    {
        var decl = Only(ParseClean("let x: int = 5\n")).Should().BeOfType<VariableDeclaration>().Subject;
        decl.Introducer.Should().Be(Introducer.Let);
        decl.IsConst.Should().BeFalse();
        decl.Name.Should().Be("x");
        AssertAt(decl, 1, 1);
        decl.NameLineStart.Should().Be(1);
        decl.NameColumnStart.Should().Be(5);
        decl.NameColumnEnd.Should().Be(6);
        decl.Type!.Name.Should().Be("int");
        decl.InitialValue.Should().BeOfType<IntegerLiteral>();
    }

    [Fact]
    public void LetTuple_IsAnAssignmentWithIntroducer_OverATupleOfNames()
    {
        var assign = Only(ParseClean("let a, b = 1, 2\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 1, 1);
        var tuple = assign.Target.Should().BeOfType<TupleLiteral>().Subject;
        tuple.Elements.Should().HaveCount(2);
        AssertName(tuple.Elements[0], "a", 1, 5);
        AssertName(tuple.Elements[1], "b", 1, 8);
    }

    [Fact]
    public void LetNestedTuple_KeepsTheNestedTupleOfNames()
    {
        var assign = Only(ParseClean("let a, (b, c) = 1, (2, 3)\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 1, 1);
        var tuple = assign.Target.Should().BeOfType<TupleLiteral>().Subject;
        AssertName(tuple.Elements[0], "a", 1, 5);
        var inner = tuple.Elements[1].Should().BeOfType<TupleLiteral>().Subject;
        AssertName(inner.Elements[0], "b", 1, 9);
        AssertName(inner.Elements[1], "c", 1, 12);
    }

    [Fact]
    public void LetStarredTuple_StarLast_IsAStarExpressionOverAName()
    {
        var assign = Only(ParseClean("let first, *rest = xs\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 1, 1);
        var tuple = assign.Target.Should().BeOfType<TupleLiteral>().Subject;
        AssertName(tuple.Elements[0], "first", 1, 5);
        var star = tuple.Elements[1].Should().BeOfType<StarExpression>().Subject;
        AssertAt(star, 1, 12);
        AssertName(star.Operand, "rest", 1, 13);
    }

    [Fact]
    public void LetStarredTuple_StarFirst_IsAStarExpressionOverAName()
    {
        var assign = Only(ParseClean("let *init, last = xs\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 1, 1);
        var tuple = assign.Target.Should().BeOfType<TupleLiteral>().Subject;
        var star = tuple.Elements[0].Should().BeOfType<StarExpression>().Subject;
        AssertName(star.Operand, "init", 1, 6);
        AssertName(tuple.Elements[1], "last", 1, 12);
    }

    [Fact]
    public void LetParenthesizedName_CanonicalizesToTheName()
    {
        // `(x)` is a redundant group; the store target is canonical (#1170), so `let (x) = 5`
        // binds `x` exactly like `let x = 5`.
        var assign = Only(ParseClean("let (x) = 5\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 1, 1);
        AssertName(assign.Target, "x", 1, 6);
    }

    [Fact]
    public void LetListDisplayTarget_CanonicalizesToATupleOfNames()
    {
        var assign = Only(ParseClean("let [a, b] = xs\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        var tuple = assign.Target.Should().BeOfType<TupleLiteral>().Subject;
        tuple.IsListDisplay.Should().BeTrue();
        AssertName(tuple.Elements[0], "a", 1, 6);
        AssertName(tuple.Elements[1], "b", 1, 9);
    }

    [Fact]
    public void LetBacktickedLet_BindsTheIdentifierLet()
    {
        // The backtick escape is the one way to name an identifier `let` (positive control for the
        // keyword refusals below).
        var assign = Only(ParseClean("let `let` = 5\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        var id = AssertName(assign.Target, "let", 1, 5);
        id.IsNameBacktickEscaped.Should().BeTrue();
    }

    [Fact]
    public void KeywordlessBacktickedLet_IsAnOrdinaryStore()
    {
        var assign = Only(ParseClean("`let` = 5\n")).Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.None);
        AssertName(assign.Target, "let", 1, 1).IsNameBacktickEscaped.Should().BeTrue();
    }

    [Fact]
    public void SuppressDecoratedLet_WrapsTheLetAssignment()
    {
        var decorated = Only(ParseClean("@suppress(SPY0451)\nlet x = 5\n")).Should().BeOfType<DecoratedStatement>().Subject;
        var assign = decorated.Statement.Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 2, 1);
        AssertName(assign.Target, "x", 2, 5);
    }

    [Fact]
    public void SuppressDecoratedAnnotatedLet_CarriesTheDecorator()
    {
        var decl = Only(ParseClean("@suppress(SPY0451)\nlet x: int = 5\n")).Should().BeOfType<VariableDeclaration>().Subject;
        decl.Introducer.Should().Be(Introducer.Let);
        decl.Decorators.Should().ContainSingle();
        AssertAt(decl, 2, 1);
        decl.NameColumnStart.Should().Be(5);
    }

    [Fact]
    public void InlineDeferLet_ParsesThroughTheSameConstructionSite()
    {
        var func = Only(ParseClean("def main():\n    defer let x = 5\n")).Should().BeOfType<FunctionDef>().Subject;
        var defer = func.Body.Should().ContainSingle().Subject.Should().BeOfType<DeferStatement>().Subject;
        var assign = defer.Body.Should().ContainSingle().Subject.Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 2, 11);
        AssertName(assign.Target, "x", 2, 15);
    }

    [Fact]
    public void LetInANestedBlock_PositionsAreTheLetTokenAndTheName()
    {
        var func = Only(ParseClean("def main():\n    if True:\n        let x = 5\n")).Should().BeOfType<FunctionDef>().Subject;
        var ifStmt = func.Body.Should().ContainSingle().Subject.Should().BeOfType<IfStatement>().Subject;
        var assign = ifStmt.ThenBody.Should().ContainSingle().Subject.Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.Let);
        AssertAt(assign, 3, 9);
        AssertName(assign.Target, "x", 3, 13);
    }

    private static ModifiedArgument OnlyArgument(string source)
    {
        var stmt = Only(ParseClean(source)).Should().BeOfType<ExpressionStatement>().Subject;
        var call = stmt.Expression.Should().BeOfType<FunctionCall>().Subject;
        return call.Arguments.Should().ContainSingle().Subject.Should().BeOfType<ModifiedArgument>().Subject;
    }

    [Fact]
    public void OutLet_IsAnInlineDeclarationWithoutAType()
    {
        var arg = OnlyArgument("f(out let x)\n");
        arg.Introducer.Should().Be(Introducer.Let);
        arg.Modifier.Should().Be(ParameterModifier.Out);
        arg.InlineName.Should().Be("x");
        arg.InlineType.Should().BeNull();
        AssertAt(arg, 1, 3);
        AssertName(arg.Argument, "x", 1, 11);
    }

    [Fact]
    public void OutLetAnnotated_IsAnInlineDeclarationWithTheType()
    {
        var arg = OnlyArgument("f(out let x: int)\n");
        arg.Introducer.Should().Be(Introducer.Let);
        arg.InlineName.Should().Be("x");
        arg.InlineType!.Name.Should().Be("int");
        AssertAt(arg, 1, 3);
        AssertName(arg.Argument, "x", 1, 11);
    }

    [Fact]
    public void OutLet_RecordsTheLetTokensOwnPosition()
    {
        // The statement start is the `out` token (col 3); the extra whitespace makes the `let`
        // column (9) underivable from `out` or from the name (col 15), so only a recorded position
        // can put a keyword highlight on it.
        var arg = OnlyArgument("f(out   let   v)\n");
        AssertAt(arg, 1, 3);
        (arg.IntroducerLine, arg.IntroducerColumn).Should().Be((1, 9));
        AssertName(arg.Argument, "v", 1, 15);
    }

    [Fact]
    public void OutLetBacktickedName_KeepsTheEscape()
    {
        var arg = OnlyArgument("f(out let `let`)\n");
        arg.Introducer.Should().Be(Introducer.Let);
        arg.InlineName.Should().Be("let");
        arg.IsNameBacktickEscaped.Should().BeTrue();
    }

    [Fact]
    public void OutInlineDeclarationWithoutLet_IsUnchanged_Control()
    {
        var annotated = OnlyArgument("f(out x: int)\n");
        annotated.Introducer.Should().Be(Introducer.None);
        annotated.InlineName.Should().Be("x");

        var bare = OnlyArgument("f(out x)\n");
        bare.Introducer.Should().Be(Introducer.None);
        bare.InlineName.Should().BeNull();
    }

    #endregion

    #region Refusals × code and position

    /// <summary>
    /// Every <c>let</c> spelling that is not a declaration, and every identifier position that
    /// used to accept the bare name <c>let</c> (the only programs this change newly rejects).
    /// Each row: source, code, line, column of the FIRST error.
    /// </summary>
    public static TheoryData<string, string, string, int, int> Refusals => new()
    {
        // label, source, code, line, col
        { "let without initializer", "let x\n", "SPY0104", 1, 6 },
        { "annotated let without initializer", "let x: int\n", "SPY0104", 1, 11 },
        { "tuple let without initializer", "let a, b\n", "SPY0104", 1, 9 },
        { "let with augmented operator", "let x += 1\n", "SPY0100", 1, 7 },
        { "tuple let with augmented operator", "let a, b += 1, 2\n", "SPY0100", 1, 10 },
        { "annotated let with augmented operator", "let x: int += 1\n", "SPY0100", 1, 12 },
        { "let with walrus", "let x := 1\n", "SPY0100", 1, 5 },
        { "let member target", "let x.y = 1\n", "SPY0107", 1, 5 },
        { "let index target", "let xs[0] = 1\n", "SPY0107", 1, 5 },
        { "let self member target", "let self.x = 1\n", "SPY0107", 1, 5 },
        { "let call target", "let f() = 1\n", "SPY0107", 1, 5 },
        { "let tuple with a member element", "let a, b.c = 1, 2\n", "SPY0107", 1, 8 },
        { "annotated let member target", "let x.y: int = 1\n", "SPY0107", 1, 5 },
        { "annotated let tuple target", "let a, b: int = 1, 2\n", "SPY0107", 1, 9 },
        { "bare identifier let assigned", "let = 5\n", "SPY0101", 1, 1 },
        { "bare let", "let\n", "SPY0101", 1, 1 },
        { "let followed by a literal", "let 5 = x\n", "SPY0101", 1, 1 },
        { "static-decorated let", "@static\nlet x = 1\n", "SPY0105", 2, 1 },
        { "ref let", "f(ref let x)\n", "SPY0100", 1, 7 },
        { "in let", "f(in let x)\n", "SPY0100", 1, 6 },
        { "out let without a name", "f(out let)\n", "SPY0104", 1, 10 },
        { "out let with a literal", "f(out let 5)\n", "SPY0104", 1, 11 },
        { "out let with a dotted backticked name", "f(out let `a.b`)\n", "SPY0104", 1, 11 },
        { "let as a parameter name", "def f(let: int) -> None:\n    pass\n", "SPY0101", 1, 7 },
        { "let as a keyword-argument name", "f(let=1)\n", "SPY0100", 1, 3 },
        { "let as a for target", "for let in xs:\n    pass\n", "SPY0100", 1, 5 },
        { "let read as an expression", "print(let)\n", "SPY0100", 1, 7 },
        { "let as an import alias", "import os as let\n", "SPY0101", 1, 14 },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void LetRefusal_ReportsTheNamedCodeAtItsPosition(string label, string source, string code, int line, int column)
    {
        _ = label;
        var (_, errors) = ParseWithErrors(source);
        errors.Should().NotBeEmpty();
        var first = errors[0];
        (first.Code, first.Line, first.Column).Should().Be((code, line, column),
            "first error: " + first.Message);
    }

    [Fact]
    public void LetRefusalMessages_NameTheRule()
    {
        static string FirstMessage(string source) => ParseWithErrors(source).Errors[0].Message;

        FirstMessage("let x\n").Should().Contain("'let' requires an initializer");
        FirstMessage("let x += 1\n").Should().Contain("'let' takes '=' only");
        FirstMessage("let x.y = 1\n").Should().Contain("'let' target must be a name or a tuple of names");
        FirstMessage("let = 5\n").Should().Contain("write `let` in backticks");
        FirstMessage("f(ref let x)\n").Should().Contain("'ref let' is not valid");
        FirstMessage("f(out let 5)\n").Should().Contain("'out let' requires a name");
    }

    [Fact]
    public void LetDotMember_IsTheKeywordQualifierRule_AnIdentifierNamedLet()
    {
        // `let.x = 1` is claimed by the keyword-qualifier rule (#1091) before ParseSimpleStatement
        // sees a Let token: it is a store to member `x` of the IDENTIFIER `let`, never a `let`
        // statement — so it stays SPY0200 (undefined `let`), exactly as before `let` was a keyword.
        var func = Only(ParseClean("def main():\n    let.x = 1\n")).Should().BeOfType<FunctionDef>().Subject;
        var assign = func.Body.Should().ContainSingle().Subject.Should().BeOfType<Assignment>().Subject;
        assign.Introducer.Should().Be(Introducer.None);
        var member = assign.Target.Should().BeOfType<MemberAccess>().Subject;
        member.Member.Should().Be("x");
        AssertName(member.Object, "let", 2, 5);

        var analysis = new CompilerApi().Analyze("def main():\n    let.x = 1\n");
        var error = analysis.Diagnostics.Where(d => d.IsError).Should().ContainSingle().Subject;
        (error.Code, error.Line, error.Column).Should().Be(("SPY0200", 2, 5), error.Message);
    }

    [Fact]
    public void LetAfterABrokenStatement_IsASyncPoint_BothErrorsReported()
    {
        // The block header's missing indent is reported with Current on the `let` token right after
        // a newline. `let` is a statement-starting sync token, so recovery resumes AT it and its own
        // refusal (no initializer) is reported too. Without Let in IsSyncToken, recovery skips the
        // whole `let y` line and only the first error survives.
        var (_, errors) = ParseWithErrors("def main():\n    if True:\n    let y\n");
        errors.Select(e => (e.Code, e.Line, e.Column)).Should().Equal(
            ("SPY0104", 3, 5),
            ("SPY0104", 3, 10));
    }

    #endregion

    #region Recovery totality — no loop stall in any body grammar

    /// <summary>
    /// Body kinds with their own grammar, each with a statement as a NON-first line.
    /// <c>{S}</c> is replaced by the statement under test.
    /// </summary>
    private static readonly (string Kind, string Template)[] Bodies =
    {
        ("union", "union U:\n    case A(v: int)\n    {S}\n"),
        ("enum", "enum E:\n    A = 1\n    {S}\n"),
        ("interface", "interface I:\n    def m(self) -> int\n    {S}\n"),
        ("struct", "struct S:\n    a: int\n    {S}\n"),
        ("class", "class C:\n    a: int = 1\n    {S}\n"),
        ("match arm body", "def main():\n    match 1:\n        case 1:\n            print(1)\n            {S}\n"),
        ("match case list", "def main():\n    match 1:\n        case 1:\n            pass\n        {S}\n"),
        ("function", "def main():\n    print(1)\n    {S}\n"),
    };

    /// <summary>
    /// Statements that start with a sync token (every keyword IsSyncToken lists that can begin a
    /// one-line statement), plus a plain identifier statement as the control.
    /// </summary>
    private static readonly string[] SyncStatements =
    {
        "let x = 5", "const X = 5", "return 1", "import os", "assert True", "raise E()",
        "type T = int", "pass", "x = 5",
    };

    public static TheoryData<string, string> BodyTimesSyncStatement()
    {
        var data = new TheoryData<string, string>();
        foreach (var (kind, _) in Bodies)
            foreach (var statement in SyncStatements)
                data.Add(kind, statement);
        return data;
    }

    private static IReadOnlyList<CompilerDiagnostic> ParserDiagnostics(string source)
    {
        var lexer = new LexerNs.Lexer(source);
        var parser = new ParserNs.Parser(lexer.TokenizeAll());
        parser.ParseModule();
        return parser.Diagnostics.GetAll();
    }

    /// <summary>
    /// A panic-mode recovery that resumes AT the token the failed item started on re-fails it on
    /// the next iteration: a SPY0906 loop stall plus a cascade. Reserving <c>let</c> as a sync
    /// token exposed it in the enum/union loops (their grammar cannot start with a statement
    /// keyword), but every sync-token keyword stalled there at 05824d52f (measured: const, return,
    /// import, assert, raise, type), and the match case list stalled on a stray Dedent even for a
    /// plain <c>x = 5</c>. The cure is one invariant in <c>Synchronize</c> (resume at the current
    /// token only when the failed item consumed a token), so the matrix spans every sync statement
    /// in every body grammar.
    /// </summary>
    [Theory]
    [MemberData(nameof(BodyTimesSyncStatement))]
    public void SyncStatementInAnyBody_NeverStallsTheParser(string kind, string statement)
    {
        var template = Bodies.Single(b => b.Kind == kind).Template;
        var diagnostics = ParserDiagnostics(template.Replace("{S}", statement));
        diagnostics.Should().NotContain(d => d.Code == DiagnosticCodes.Infrastructure.ParserLoopStall,
            string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Message} @{d.Line}:{d.Column}")));
    }

    /// <summary>
    /// The parser-diagnostic count (errors + warnings) the base apphost @ 05824d52f reported for the
    /// SAME text, where `let` was a plain identifier (so `let x = 5` was the identifier statement
    /// `let` followed by junk). Measured with `emit diagnostics` filtered to SPY01xx + SPY0906.
    /// </summary>
    public static TheoryData<string, int> LetBaseParserDiagnosticCounts => new()
    {
        { "union", 1 },
        { "enum", 1 },
        { "interface", 1 },
        { "struct", 1 },
        { "class", 1 },
        { "match arm body", 1 },
        { "match case list", 3 },
        { "function", 1 },
    };

    [Theory]
    [MemberData(nameof(LetBaseParserDiagnosticCounts))]
    public void LetInAnyBody_ReportsNoMoreParserDiagnosticsThanBase(string kind, int baseCount)
    {
        var template = Bodies.Single(b => b.Kind == kind).Template;
        var diagnostics = ParserDiagnostics(template.Replace("{S}", "let x = 5"));
        diagnostics.Count.Should().BeLessThanOrEqualTo(baseCount,
            string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Message} @{d.Line}:{d.Column}")));
    }

    #endregion
}
