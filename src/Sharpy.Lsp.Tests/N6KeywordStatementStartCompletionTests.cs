using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Lsp.Handlers;
using Xunit;

namespace Sharpy.Lsp.Tests;

/// <summary>
/// plan-4f7aad T11, #2424 c17: completion offers <c>global</c> / <c>nonlocal</c> at a statement's
/// start and nowhere else. Before the fix it offered them inside <c>print(x)</c> (any position a
/// function body's span reached) and missed them on a blank indented line after a body's last
/// statement (a position no node's span reaches). Each cell is a cursor on one input; every absence
/// is paired with the same input's statement-start control, which offers both words.
/// </summary>
public class N6KeywordStatementStartCompletionTests : IDisposable
{
    private const string Uri = "file:///n6-keyword-position.spy";

    // 0-based lines. `f` is nested in `outer`, so a statement of f's body takes both words; `top` is
    // top-level, so its body takes `global` only. Lines 8, 15, 16 and 21 hold only the indentation an
    // editor leaves on a new line.
    private static readonly string Source = string.Join("\n", new[]
    {
        "class P:",                    // 0
        "    v: int = 0",              // 1
        "",                            // 2
        "def outer(p: P) -> None:",    // 3
        "    def f() -> None:",        // 4
        "        y = 1",               // 5
        "        if y > 0:",           // 6
        "            print(y)",        // 7
        "        ",                    // 8
        "        print(y, 2)",         // 9
        "        print(p.v + y)",      // 10
        "        print(",              // 11
        "            y)",              // 12
        "        if y > 1:",           // 13
        "            print(y)",        // 14
        "            ",                // 15
        "        ",                    // 16
        "    f()",                     // 17
        "",                            // 18
        "def top() -> None:",          // 19
        "    print(1)",                // 20
        "    ",                        // 21
        "",                            // 22
        "def main() -> None:",         // 23
        "    outer(P())",              // 24
        "    top()",                   // 25
    }) + "\n";

    private static readonly (int Line, int Col) StatementStart = (5, 8);

    /// <summary>Cursor → (line, character, whether `global` is offered, whether `nonlocal` is).</summary>
    private static readonly (string Name, int Line, int Col, bool Global, bool Nonlocal)[] Positions =
    {
        ("statementStartInANestedBody", 5, 8, true, true),
        ("blankLineBetweenStatements", 8, 8, true, true),
        ("blankLineAfterANestedBlockThatEndsTheBody", 15, 12, true, true),
        ("blankLineAfterTheBodysLastStatement", 16, 8, true, true),
        ("blankLineAfterATopLevelBodysLastStatement", 21, 4, true, false),
        ("insideACallsParentheses", 7, 18, false, false),
        ("midExpressionOperand", 10, 20, false, false),
        ("argumentListAfterAComma", 9, 17, false, false),
        ("afterADot", 10, 16, false, false),
        ("argumentListContinuedOnALaterLine", 12, 12, false, false),
    };

    private readonly CompilerApi _api = new();
    private readonly SharpyWorkspace _workspace;
    private readonly LanguageService _languageService;

    public N6KeywordStatementStartCompletionTests()
    {
        _workspace = new SharpyWorkspace(_api, NullLogger<SharpyWorkspace>.Instance);
        _languageService = new LanguageService(_workspace, _api, NullLogger<LanguageService>.Instance);
    }

    public void Dispose()
    {
        _languageService.Dispose();
        _workspace.Dispose();
    }

    public static TheoryData<string, string> Matrix()
    {
        var data = new TheoryData<string, string>();
        foreach (var position in Positions)
        {
            foreach (var keyword in new[] { "global", "nonlocal" })
                data.Add(position.Name, keyword);
        }

        return data;
    }

    [Fact]
    public void Program_AnalyzesClean()
    {
        var analysis = _api.Analyze(Source);
        analysis.Success.Should().BeTrue(
            "the probe is a valid program: {0}", string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Completion_OffersTheKeyword_OnlyAtAStatementStart(string positionName, string keyword)
    {
        var position = Positions.Single(p => p.Name == positionName);
        var offered = keyword == "global" ? position.Global : position.Nonlocal;

        var labels = await KeywordCompletionsAsync(position.Line, position.Col);

        if (offered)
        {
            labels.Should().Contain(keyword, "{0} ({1}:{2}) is a statement start of a function body",
                positionName, position.Line, position.Col);
            return;
        }

        labels.Should().NotContain(keyword, "{0} ({1}:{2}) is no statement start", positionName, position.Line, position.Col);

        if (position.Global || position.Nonlocal)
            return;

        // The absence's positive control on the same input: the statement start offers the word.
        var control = await KeywordCompletionsAsync(StatementStart.Line, StatementStart.Col);
        control.Should().Contain(keyword, "positive control: a statement start of the same body offers `{0}`", keyword);
    }

    private async Task<string[]> KeywordCompletionsAsync(int line, int col)
    {
        _workspace.OpenDocument(Uri, Source, 1);
        var list = await new SharpyCompletionHandler(_languageService, _api).Handle(
            new CompletionParams
            {
                TextDocument = new TextDocumentIdentifier(Uri),
                Position = new Position(line, col),
                Context = new CompletionContext { TriggerKind = CompletionTriggerKind.Invoked },
            },
            CancellationToken.None);
        list.Should().Contain(i => i.Kind != CompletionItemKind.Keyword,
            "positive control: scope completion answers at {0}:{1}", line, col);
        return list.Where(i => i.Kind == CompletionItemKind.Keyword).Select(i => i.Label).ToArray();
    }
}
