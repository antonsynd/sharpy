using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Formatting;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Pretty;
using Sharpy.Compiler.Tests.Conformance;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;
using LexerNs = Sharpy.Compiler.Lexer;
using ParserNs = Sharpy.Compiler.Parser;

namespace Sharpy.Compiler.Tests.Parser;

/// <summary>
/// plan-074752 D1 / A2 (#2424): <c>global a, b</c> and <c>nonlocal a, b</c> parse to
/// <see cref="GlobalStatement"/> / <see cref="NonlocalStatement"/> holding each name with its own
/// span, and parse, unparse and format to themselves in every statement body of roster 4
/// (<c>NameResolutionRosters.StoreBodies</c>, hosted by the differential's own <c>Host</c>; never
/// listed here) × keyword × {one name, two names}. Syntax only: which binding a declared store
/// writes is D2–D4's (T3, T4).
/// </summary>
public class GlobalNonlocalStatementTests : IntegrationTestBase
{
    public GlobalNonlocalStatementTests(ITestOutputHelper output) : base(output) { }

    private static readonly string[] Keywords = { "global", "nonlocal" };

    private static readonly string[][] NameLists = { new[] { "x0" }, new[] { "x0", "x1" } };

    /// <summary>Roster 4's statement bodies, read from the roster.</summary>
    private static IReadOnlyList<ReadPosition> Bodies() =>
        NameResolutionRosters.StoreBodies.Keys
            .Where(NameResolutionDifferentialTests.IsStatementBody)
            .OrderBy(p => p)
            .ToList();

    public static IEnumerable<object[]> Cells() =>
        from body in Bodies()
        from keyword in Keywords
        from names in NameLists
        select new object[] { body.ToString(), keyword, names.Length };

    [Fact]
    public void Cells_AreRoster4sStatementBodies_TimesKeyword_TimesNameCount()
    {
        // A measured literal, not the roster again: the eleven statement bodies of roster 4.
        Bodies().Should().HaveCount(11);
        Cells().Should().HaveCount(11 * 2 * 2);
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void Declaration_ParsesUnparsesAndFormats_ToItself(string body, string keyword, int nameCount)
    {
        var names = NameLists[nameCount - 1];
        var declaration = $"{keyword} {string.Join(", ", names)}";
        var (lines, call) = NameResolutionDifferentialTests.Host(Enum.Parse<ReadPosition>(body), new[] { declaration });
        var source = string.Join("\n", lines.Concat(new[] { "", "", "def main():" }).Concat(call.Select(c => "    " + c))) + "\n";
        var declarationLine = lines.Single(l => l.TrimStart() == declaration);

        // Parse: one node of the keyword's kind, each name at its own token.
        var module = Parse(source);
        var nodes = Declarations(module).ToList();
        nodes.Should().ContainSingle($"one declaration in:\n{source}");
        var (kind, declared) = nodes[0];
        kind.Should().Be(keyword == "global" ? typeof(GlobalStatement) : typeof(NonlocalStatement));
        declared.Select(n => n.Name).Should().Equal(names);
        foreach (var n in declared)
        {
            n.Span.Should().NotBeNull();
            source.Substring(n.Span!.Value.Start, n.Span.Value.Length).Should().Be(n.Name, "the name's span is its own token");
            n.LineStart.Should().Be(lines.IndexOf(declarationLine) + 1);
            n.ColumnStart.Should().Be(declarationLine.IndexOf(n.Name, keyword.Length, StringComparison.Ordinal) + 1);
        }

        // Unparse: the line is written back as written, and re-parses to the same tree.
        var unparsed = Unparser.Unparse(module);
        unparsed.Split('\n').Should().Contain(declarationLine, $"unparsed:\n{unparsed}");
        AssertSameTree(module, Parse(unparsed), source, unparsed);

        // Format: the declaration formats to itself, exactly where its `pass` twin formats to `pass` (the formatter's
        // blank-line layout around the host is the host's, not the statement's), and formatting is idempotent.
        var formatted = FormatterService.Format(source);
        formatted.Diagnostics.Should().BeEmpty();
        formatted.FormattedText.Split('\n').Should().ContainSingle(l => l == declarationLine, $"formatted:\n{formatted.FormattedText}");
        var passLine = declarationLine[..^declaration.Length] + "pass";
        var twin = FormatterService.Format(source.Replace(declarationLine + "\n", passLine + "\n", StringComparison.Ordinal)).FormattedText;
        formatted.FormattedText.Replace(declarationLine + "\n", passLine + "\n", StringComparison.Ordinal).Should().Be(twin);
        FormatterService.Format(formatted.FormattedText).FormattedText.Should().Be(formatted.FormattedText);
        AssertSameTree(module, Parse(formatted.FormattedText), source, formatted.FormattedText);
    }

    [Theory]
    [InlineData("global")]
    [InlineData("nonlocal")]
    public void BacktickEscapedName_KeepsItsEscape(string keyword)
    {
        var source = $"def f() -> None:\n    {keyword} `type`, x0\n    pass\n";
        var module = Parse(source);
        var declared = Declarations(module).Single().Names;
        declared.Select(n => (n.Name, n.IsNameBacktickEscaped)).Should().Equal(("type", true), ("x0", false));
        source.Substring(declared[0].Span!.Value.Start, declared[0].Span!.Value.Length).Should().Be("`type`");

        var unparsed = Unparser.Unparse(module);
        unparsed.Should().Contain($"    {keyword} `type`, x0\n");
        FormatterService.Format(source).FormattedText.Should().Be(source);
    }

    /// <summary>python's grammar is <c>NAME (',' NAME)*</c>: an empty list, a trailing comma, parentheses and a dotted
    /// name are its SyntaxError (python3 3.15.2) and the parser's SPY0101 at the offending token.</summary>
    [Theory]
    [InlineData("global", "    global\n", 2, 11)]
    [InlineData("global", "    global x,\n", 2, 14)]
    [InlineData("global", "    global (x)\n", 2, 12)]
    [InlineData("nonlocal", "    nonlocal\n", 2, 13)]
    [InlineData("nonlocal", "    nonlocal x, y,\n", 2, 19)]
    [InlineData("nonlocal", "    nonlocal (x)\n", 2, 14)]
    public void MalformedNameList_IsRefusedAtTheToken(string keyword, string line, int errorLine, int errorColumn)
    {
        var errors = ParseErrors("def f() -> None:\n" + line);
        errors.Should().NotBeEmpty(keyword);
        errors[0].Code.Should().Be("SPY0101");
        (errors[0].Line, errors[0].Column).Should().Be((errorLine, errorColumn));
    }

    [Theory]
    [InlineData("global")]
    [InlineData("nonlocal")]
    public void DottedName_IsRefused(string keyword)
    {
        var errors = ParseErrors($"def f() -> None:\n    {keyword} a.b\n");
        errors.Should().NotBeEmpty();
        errors.Select(e => e.Code).Should().NotContain("SPY0134", "SPY0134 is retired (plan-074752 D1)");
    }

    /// <summary>
    /// A body that holds members, not statements, keeps its own structural refusal for the words, as it does for every
    /// statement but <c>pass</c>: an enum body's member parser reads a name (SPY0101, naming the reserved word), a union
    /// body's reads <c>case</c> or <c>def</c> (SPY0104). Positive control: the same body with the line removed parses.
    /// </summary>
    [Theory]
    [InlineData("enum E:\n    A = 1\n{0}\n", "SPY0101")]
    [InlineData("union U:\n    case A\n{0}\n", "SPY0104")]
    public void MemberOnlyBody_KeepsItsStructuralRefusal(string template, string code)
    {
        foreach (var keyword in Keywords)
        {
            var errors = ParseErrors(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, $"    {keyword} x0"));
            errors.Should().NotBeEmpty();
            errors[0].Code.Should().Be(code, keyword);
            (errors[0].Line, errors[0].Column).Should().Be((3, 5));
        }

        ParseErrors(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, "")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("global_x")]
    [InlineData("nonlocal_x")]
    [InlineData("xglobal")]
    public void KeywordPrefixedIdentifier_LexesAsAnIdentifier(string name)
    {
        var lexer = new LexerNs.Lexer($"{name} = 1\n");
        var tokens = lexer.TokenizeAll();
        tokens[0].Type.Should().Be(LexerNs.TokenType.Identifier);
        tokens[0].Value.Should().Be(name);
        ParseErrors($"def f() -> None:\n    {name}: int = 1\n").Should().BeEmpty();
    }

    /// <summary>
    /// The sanity cell: a declaration with no store over it is a no-op that compiles and runs (no ICE), from a function
    /// and a nested function. Its value is python's (python3 3.15.2 prints 7 and 4) and stays so under the rule: the
    /// declared names resolve to the module variable and the enclosing local.
    /// </summary>
    [Fact]
    public void DeclarationWithoutAStore_CompilesAndRuns()
    {
        const string source = """
            counter: int = 7

            def read_counter() -> int:
                global counter
                return counter

            def outer() -> int:
                n: int = 3
                def inner() -> int:
                    nonlocal n
                    return n + 1
                return inner()

            def main():
                print(read_counter())
                print(outer())
            """;

        var result = CompileAndExecute(source);

        result.Success.Should().BeTrue(string.Join("; ", result.CompilationErrors));
        result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal).Should().Be("7\n4\n");
    }

    private static Module Parse(string source)
    {
        var lexer = new LexerNs.Lexer(source);
        var parser = new ParserNs.Parser(lexer.TokenizeAll());
        var module = parser.ParseModule();
        lexer.Diagnostics.GetErrors().Concat(parser.Diagnostics.GetErrors()).Should().BeEmpty($"source:\n{source}");
        return module;
    }

    private static List<Sharpy.Compiler.Diagnostics.CompilerDiagnostic> ParseErrors(string source)
    {
        var lexer = new LexerNs.Lexer(source);
        var parser = new ParserNs.Parser(lexer.TokenizeAll());
        parser.ParseModule();
        return lexer.Diagnostics.GetErrors().Concat(parser.Diagnostics.GetErrors()).ToList();
    }

    private static IEnumerable<(Type Kind, IReadOnlyList<DeclaredName> Names)> Declarations(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            switch (node)
            {
                case GlobalStatement g:
                    yield return (typeof(GlobalStatement), g.Names);
                    break;
                case NonlocalStatement n:
                    yield return (typeof(NonlocalStatement), n.Names);
                    break;
            }

            foreach (var child in node.GetChildNodes())
                stack.Push(child);
        }
    }

    private static void AssertSameTree(Module expected, Module actual, string source, string unparsed)
    {
        var normalizer = AstNormalizer.Instance;
        StructuralEqualityComparer.Instance.Equals(normalizer.NormalizeModule(expected), normalizer.NormalizeModule(actual))
            .Should().BeTrue($"round-trip.\nsource:\n{source}\nunparsed:\n{unparsed}");
    }
}
