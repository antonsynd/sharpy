using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Lsp.Handlers;
using Xunit;
using static Sharpy.Lsp.Handlers.SharpySemanticTokensHandler;

namespace Sharpy.Lsp.Tests;

/// <summary>
/// plan-074752 A8 (N6, #2424): <c>global</c> and <c>nonlocal</c> are keywords in semantic tokens
/// and completion, and a declared name is an occurrence of the outer binding it names — hover,
/// go-to-definition, references and rename reach that binding from the declaration line, and reach
/// the declaration line from the binding and from every read and store of it in the function.
/// The declared names are not child nodes, so the cursor lands on the statement; the checker
/// records each name's binding (<c>SemanticInfo.SetDeclaredNameSymbol</c>) and its extent as a
/// reference. M8: the reference left out of that setter, rename leaves <c>global x</c> stale.
/// </summary>
public class N6DeclaredNameLspTests : IDisposable
{
    private const string Uri = "file:///n6.spy";

    // 0-based: line 4 is "    global counter, step" — `global` 4, `counter` 11, `step` 20;
    // line 5 is "    counter = counter + step" — store 4, read 14, `step` 24.
    private const string GlobalSource =
        "counter: int = 0\n"
        + "step: int = 1\n"
        + "\n"
        + "def bump() -> None:\n"
        + "    global counter, step\n"
        + "    counter = counter + step\n"
        + "\n"
        + "def main():\n"
        + "    bump()\n"
        + "    print(counter)\n";

    // 0-based: line 1 binds `total` at 4; line 3 is "        nonlocal total" — `nonlocal` 8,
    // `total` 17; line 4 stores it at 8; line 7 reads it at 11.
    private const string NonlocalSource =
        "def outer() -> int:\n"
        + "    total = 0\n"
        + "    def add(n: int) -> None:\n"
        + "        nonlocal total\n"
        + "        total += n\n"
        + "    add(2)\n"
        + "    add(3)\n"
        + "    return total\n"
        + "\n"
        + "def main():\n"
        + "    print(outer())\n";

    // A read after a declared store binds the chain member the store left (0-based line 5, col 10).
    private const string ReadAfterStoreSource =
        "counter: int = 0\n"
        + "\n"
        + "def bump() -> None:\n"
        + "    global counter\n"
        + "    counter = 5\n"
        + "    print(counter)\n"
        + "\n"
        + "def main():\n"
        + "    bump()\n";

    private static readonly (int Line, int Col)[] CounterOccurrences = { (0, 0), (4, 11), (5, 4), (5, 14), (9, 10) };
    private static readonly (int Line, int Col)[] TotalOccurrences = { (1, 4), (3, 17), (4, 8), (7, 11) };

    private readonly CompilerApi _api = new();
    private readonly SharpyWorkspace _workspace;
    private readonly LanguageService _languageService;

    public N6DeclaredNameLspTests()
    {
        _workspace = new SharpyWorkspace(_api, NullLogger<SharpyWorkspace>.Instance);
        _languageService = new LanguageService(_workspace, _api, NullLogger<LanguageService>.Instance);
    }

    public void Dispose()
    {
        _languageService.Dispose();
        _workspace.Dispose();
    }

    [Theory]
    [InlineData(GlobalSource)]
    [InlineData(NonlocalSource)]
    [InlineData(ReadAfterStoreSource)]
    public void Program_AnalyzesClean(string source)
    {
        var analysis = _api.Analyze(source);
        analysis.Success.Should().BeTrue(
            "the probe programs are valid N6: {0}", string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));
    }

    // ── Hover ───────────────────────────────────────────────────────────────

    [Fact]
    public void Hover_OnAGlobalName_ShowsTheModuleBinding_NarrowedToTheName()
    {
        var analysis = _api.Analyze(GlobalSource);
        var hover = new HoverService(_api).GetHoverResult(analysis, 5, 12);

        hover.Should().NotBeNull("a name of `global counter` is the module's `counter`");
        hover!.Markdown.Should().Contain("counter").And.Contain("int");
        (hover.HighlightLineStart, hover.HighlightColumnStart, hover.HighlightColumnEnd)
            .Should().Be((5, 12, 19), "the highlight is the declared name, not the whole statement");

        var second = new HoverService(_api).GetHoverResult(analysis, 5, 21);
        second.Should().NotBeNull("the second name of `global counter, step` is the module's `step`");
        second!.Markdown.Should().Contain("step");
    }

    [Fact]
    public void Hover_OnANonlocalName_ShowsTheEnclosingBinding()
    {
        var analysis = _api.Analyze(NonlocalSource);
        var hover = new HoverService(_api).GetHoverMarkdown(analysis, 4, 18);

        hover.Should().NotBeNull("a name of `nonlocal total` is outer()'s `total`");
        hover.Should().Contain("total").And.Contain("int");
    }

    [Fact]
    public void Hover_OnTheKeyword_IsEmpty_WhileTheNameOnTheSameLineHovers()
    {
        var analysis = _api.Analyze(GlobalSource);
        var service = new HoverService(_api);

        service.GetHoverMarkdown(analysis, 5, 5).Should().BeNull("the keyword names no binding");
        service.GetHoverMarkdown(analysis, 5, 12).Should().NotBeNull("positive control: the name on that line");
    }

    // ── Go to definition ────────────────────────────────────────────────────

    [Theory]
    [InlineData(4, 11)] // the declared name
    [InlineData(5, 4)]  // a store under the declaration
    [InlineData(5, 14)] // a read under the declaration
    public async Task Definition_FromTheFunction_IsTheModuleBinding(int line, int col)
    {
        var location = await DefinitionAsync(GlobalSource, line, col);

        location.Should().NotBeNull();
        (location!.Range.Start.Line, location.Range.Start.Character).Should().Be((0, 0),
            "`counter` under `global counter` is the module variable declared on line 0");
    }

    [Theory]
    [InlineData(3, 11)] // the declared name
    [InlineData(4, 4)]  // the store
    [InlineData(5, 10)] // a read after the store
    public async Task Definition_AfterADeclaredStore_IsStillTheModuleBinding(int line, int col)
    {
        var location = await DefinitionAsync(ReadAfterStoreSource, line, col);

        location.Should().NotBeNull();
        (location!.Range.Start.Line, location.Range.Start.Character).Should().Be((0, 0),
            "the store writes the module's `counter` and the read reads it: neither is a binding of bump()");
    }

    [Theory]
    [InlineData(3, 17)] // the declared name
    [InlineData(4, 8)]  // a store under the declaration
    public async Task Definition_FromTheNestedFunction_IsTheEnclosingBinding(int line, int col)
    {
        var location = await DefinitionAsync(NonlocalSource, line, col);

        location.Should().NotBeNull();
        (location!.Range.Start.Line, location.Range.Start.Character).Should().Be((1, 4),
            "`total` under `nonlocal total` is outer()'s `total`, bound on line 1");
    }

    // ── References ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 0)]  // the module binding
    [InlineData(4, 11)] // the declared name
    [InlineData(5, 4)]  // the store
    public async Task References_OfAGlobal_IncludeTheDeclarationLine(int line, int col)
    {
        var refs = await ReferencesAsync(GlobalSource, line, col);

        refs.Should().BeEquivalentTo(CounterOccurrences,
            "every occurrence of the module's `counter`: its declaration, `global counter`, the store, "
            + "the read in bump(), the read in main()");
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(3, 17)]
    public async Task References_OfANonlocal_IncludeTheDeclarationLine(int line, int col)
    {
        var refs = await ReferencesAsync(NonlocalSource, line, col);

        refs.Should().BeEquivalentTo(TotalOccurrences);
    }

    // ── Rename ──────────────────────────────────────────────────────────────

    /// <summary>M8's guard: renaming the module binding rewrites `global counter` with it.</summary>
    [Fact]
    public async Task Rename_FromTheModuleBinding_RewritesTheGlobalDeclarationLine()
    {
        var edits = await RenameAsync(GlobalSource, 0, 0, "tally");

        edits.Should().ContainEquivalentOf((4, 11, 18),
            "the name in `global counter` is the binding's spelling; left alone it names a module "
            + "variable that no longer exists (SPY0623)");
        edits.Should().BeEquivalentTo(CounterOccurrences.Select(o => (o.Line, o.Col, o.Col + 7)));
    }

    [Fact]
    public async Task Rename_FromTheDeclaredName_RewritesEveryOccurrence()
    {
        var edits = await RenameAsync(GlobalSource, 4, 20, "delta");

        edits.Should().BeEquivalentTo(new[] { (1, 0, 4), (4, 20, 24), (5, 24, 28) },
            "the second declared name renames the module's `step` and its read, and nothing of `counter`");
    }

    [Fact]
    public async Task Rename_OfANonlocal_RewritesTheDeclarationLine()
    {
        var edits = await RenameAsync(NonlocalSource, 1, 4, "acc");

        edits.Should().BeEquivalentTo(TotalOccurrences.Select(o => (o.Line, o.Col, o.Col + 5)));
    }

    // ── Semantic tokens ─────────────────────────────────────────────────────

    [Fact]
    public void SemanticTokens_TheWordsAreKeywords_TheNamesVariables()
    {
        var globalTokens = TokensOf(GlobalSource);
        globalTokens.Should().Contain(t => t.Line == 4 && t.Col == 4 && t.Length == 6 && t.TokenType == TKeyword);
        globalTokens.Should().Contain(t => t.Line == 4 && t.Col == 11 && t.Length == 7 && t.TokenType == TVariable);
        globalTokens.Should().Contain(t => t.Line == 4 && t.Col == 20 && t.Length == 4 && t.TokenType == TVariable);

        var nonlocalTokens = TokensOf(NonlocalSource);
        nonlocalTokens.Should().Contain(t => t.Line == 3 && t.Col == 8 && t.Length == 8 && t.TokenType == TKeyword);
        nonlocalTokens.Should().Contain(t => t.Line == 3 && t.Col == 17 && t.Length == 5 && t.TokenType == TVariable);
    }

    // ── Completion ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Completion_InAFunctionBody_OffersGlobal_NotNonlocal()
    {
        var labels = await KeywordCompletionsAsync(GlobalSource, 5, 4);

        labels.Should().BeEquivalentTo(new[] { "global" },
            "bump() is a top-level function: `global` can name a module binding, `nonlocal` has no "
            + "enclosing function to name");
    }

    [Fact]
    public async Task Completion_InANestedFunctionBody_OffersBoth()
    {
        var labels = await KeywordCompletionsAsync(NonlocalSource, 4, 8);

        labels.Should().BeEquivalentTo(new[] { "global", "nonlocal" });
    }

    [Fact]
    public async Task Completion_AtModuleLevel_OffersNeither_WhileTheScopeCompletes()
    {
        _workspace.OpenDocument(Uri, GlobalSource, 1);
        var list = await CompleteAsync(2, 0);

        list.Should().Contain(i => i.Label == "counter", "positive control: scope completion answers here");
        list.Should().NotContain(i => i.Kind == CompletionItemKind.Keyword,
            "N6 refuses both words at module level (SPY0623)");
    }

    // ── Completion matrix: body host × keyword × cursor ─────────────────────
    //
    // The checker accepts both declarations in every function-like body (each body DeclareN6Names is
    // called on: a def, a property accessor, a property observer, an event accessor), `nonlocal` naming
    // a binding only where another function-like body encloses that one before a type body or the
    // module. `@@` marks the host body's first line; `Nested` says whether a function-like body
    // encloses the host's.

    private static readonly (string Name, bool Nested, string Source)[] CompletionHosts =
    {
        ("function", false,
            "def host() -> None:\n"
            + "    @@\n"
            + "    pass\n"),
        ("method", false,
            "class C:\n"
            + "    def host(self) -> None:\n"
            + "        @@\n"
            + "        pass\n"),
        ("nestedDefInFunction", true,
            "def outer() -> None:\n"
            + "    def host() -> None:\n"
            + "        @@\n"
            + "        pass\n"
            + "    host()\n"),
        ("nestedDefInMethod", true,
            "class C:\n"
            + "    def m(self) -> None:\n"
            + "        def host() -> None:\n"
            + "            @@\n"
            + "            pass\n"
            + "        host()\n"),
        ("nestedDefInSetter", true,
            "class C:\n"
            + "    _v: int = 0\n"
            + "\n"
            + "    property set v(self, value: int):\n"
            + "        def host() -> None:\n"
            + "            @@\n"
            + "            pass\n"
            + "        host()\n"
            + "        self._v = value\n"),
        ("nestedDefInModuleSetter", true,
            "_backing: int = 0\n"
            + "\n"
            + "property set level(v: int):\n"
            + "    def host() -> None:\n"
            + "        @@\n"
            + "        pass\n"
            + "    host()\n"),
        ("classGetter", false,
            "class C:\n"
            + "    property get v(self) -> int:\n"
            + "        @@\n"
            + "        return 1\n"),
        ("classSetter", false,
            "class C:\n"
            + "    _v: int = 0\n"
            + "\n"
            + "    property set v(self, value: int):\n"
            + "        @@\n"
            + "        self._v = value\n"),
        ("moduleSetter", false,
            "_backing: int = 0\n"
            + "\n"
            + "property set level(v: int):\n"
            + "    @@\n"
            + "    pass\n"),
        ("eventAdd", false,
            "delegate Handler() -> None\n"
            + "\n"
            + "class P:\n"
            + "    _hs: list[Handler] = []\n"
            + "\n"
            + "    event add on_x(self, handler: Handler):\n"
            + "        @@\n"
            + "        self._hs.append(handler)\n"
            + "\n"
            + "    event remove on_x(self, handler: Handler):\n"
            + "        self._hs.remove(handler)\n"),
        ("observer", false,
            "class C:\n"
            + "    property health: int = 100\n"
            + "        before_set(new_value):\n"
            + "            @@\n"
            + "            print(new_value)\n"),
        ("nestedDefInObserver", true,
            "class C:\n"
            + "    property health: int = 100\n"
            + "        after_set(old_value):\n"
            + "            def host() -> None:\n"
            + "                @@\n"
            + "                pass\n"
            + "            host()\n"),
    };

    public static TheoryData<string, string, string> CompletionMatrix()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var host in CompletionHosts)
        {
            foreach (var keyword in new[] { "global", "nonlocal" })
            {
                foreach (var cursor in new[] { "typedPrefix", "blankFirstLine" })
                    data.Add(host.Name, keyword, cursor);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CompletionMatrix))]
    public async Task Completion_Matrix_OffersEachKeywordWhereTheCheckerAcceptsIt(
        string hostName, string keyword, string cursor)
    {
        var host = CompletionHosts.Single(h => h.Name == hostName);
        var lines = host.Source.Split('\n');
        var line = Array.FindIndex(lines, l => l.Contains("@@", StringComparison.Ordinal));
        var indent = lines[line].IndexOf("@@", StringComparison.Ordinal);
        var typed = cursor == "typedPrefix" ? keyword[..3] : "";
        var source = host.Source.Replace("@@", typed, StringComparison.Ordinal);

        var labels = await KeywordCompletionsAsync(source, line, indent + typed.Length);

        var offered = keyword == "global" || host.Nested;
        if (offered)
        {
            labels.Should().Contain(keyword,
                "`{0}` is a statement of the {1} body, which is function-like", keyword, hostName);
        }
        else
        {
            labels.Should().NotContain(keyword,
                "no function-like body encloses the {0} body, so `nonlocal` has nothing to name", hostName);
            labels.Should().Contain("global", "positive control: the same position offers `global`");
        }
    }

    public static TheoryData<string> UngatedCompletionHosts()
    {
        var data = new TheoryData<string>();
        foreach (var host in CompletionHosts.Where(h => !h.Source.Contains("_set(", StringComparison.Ordinal)))
            data.Add(host.Name);
        return data;
    }

    /// <summary>The matrix's oracle: the checker accepts `global` in each host body (observers sit
    /// behind their feature gate, SPY0331, so they are left out here).</summary>
    [Theory]
    [MemberData(nameof(UngatedCompletionHosts))]
    public void Completion_Matrix_TheCheckerAcceptsGlobalInEachHost(string hostName)
    {
        var host = CompletionHosts.Single(h => h.Name == hostName);
        var analysis = _api.Analyze("g: int = 0\n" + host.Source.Replace("@@", "global g", StringComparison.Ordinal));
        analysis.Success.Should().BeTrue(
            "the checker accepts `global` in the {0} body: {1}",
            hostName, string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));
    }

    // ── Definition matrix: occurrence × declaration × store form ────────────

    // 0-based: `x` is bound at 0:0 / 1:4; the store is on line 4, the read `print(x)` on line 5.
    private const string GlobalStoreTemplate =
        "x: int = 0\n"
        + "\n"
        + "def f() -> None:\n"
        + "    global x\n"
        + "    @@\n"
        + "    print(x)\n";

    private const string NonlocalStoreTemplate =
        "def outer() -> None:\n"
        + "    x = 0\n"
        + "    def f() -> None:\n"
        + "        nonlocal x\n"
        + "        @@\n"
        + "        print(x)\n"
        + "    f()\n";

    // The store and the column of its target within the statement.
    private static readonly (string Name, string Store, int TargetOffset)[] StoreForms =
    {
        ("plain", "x = 5", 0),
        ("augmented", "x += 5", 0),
        ("tuple", "x, y = 5, 6", 0),
        ("walrus", "print((x := 5))", 7),
    };

    public static TheoryData<string, string, string> DefinitionMatrix()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var occurrence in new[] { "readAfter", "target" })
        {
            foreach (var declaration in new[] { "global", "nonlocal" })
            {
                foreach (var form in StoreForms)
                    data.Add(occurrence, declaration, form.Name);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(DefinitionMatrix))]
    public async Task Definition_Matrix_ADeclaredStoreAndTheReadAfterItReachTheOuterBinding(
        string occurrence, string declaration, string formName)
    {
        var form = StoreForms.Single(f => f.Name == formName);
        var isGlobal = declaration == "global";
        var source = (isGlobal ? GlobalStoreTemplate : NonlocalStoreTemplate)
            .Replace("@@", form.Store, StringComparison.Ordinal);
        var indent = isGlobal ? 4 : 8;

        var analysis = _api.Analyze(source);
        analysis.Success.Should().BeTrue(
            "the probe is valid N6: {0}", string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));

        var (line, col) = occurrence == "target"
            ? (4, indent + form.TargetOffset)
            : (5, indent + "print(".Length);
        var location = await DefinitionAsync(source, line, col);

        location.Should().NotBeNull("the {0} at {1}:{2} names the outer `x`", occurrence, line, col);
        (location!.Range.Start.Line, location.Range.Start.Character).Should().Be(
            isGlobal ? (0, 0) : (1, 4),
            "under `{0} x` the {1} store writes the outer `x`, and a read after it reads it",
            declaration, formName);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private async Task<Location?> DefinitionAsync(string source, int line, int col)
    {
        _workspace.OpenDocument(Uri, source, 1);
        var result = await new SharpyDefinitionHandler(_languageService, _api).Handle(
            new DefinitionParams
            {
                TextDocument = new TextDocumentIdentifier(Uri),
                Position = new Position(line, col),
            },
            CancellationToken.None);
        return result?.SingleOrDefault()?.Location;
    }

    private async Task<(int Line, int Col)[]> ReferencesAsync(string source, int line, int col)
    {
        _workspace.OpenDocument(Uri, source, 1);
        var result = await new SharpyReferencesHandler(_workspace, _languageService, _api).Handle(
            new ReferenceParams
            {
                TextDocument = new TextDocumentIdentifier(Uri),
                Position = new Position(line, col),
                Context = new ReferenceContext { IncludeDeclaration = true },
            },
            CancellationToken.None);
        result.Should().NotBeNull("the cursor at {0}:{1} resolves to a binding", line, col);
        return result!.Select(l => (l.Range.Start.Line, l.Range.Start.Character)).ToArray();
    }

    private async Task<(int Line, int Start, int End)[]> RenameAsync(string source, int line, int col, string newName)
    {
        _workspace.OpenDocument(Uri, source, 1);
        var result = await new SharpyRenameHandler(
                _workspace, _languageService, _api, NullLogger<SharpyRenameHandler>.Instance)
            .Handle(
                new RenameParams
                {
                    TextDocument = new TextDocumentIdentifier(Uri),
                    Position = new Position(line, col),
                    NewName = newName,
                },
                CancellationToken.None);
        result.Should().NotBeNull("the cursor at {0}:{1} resolves to a renameable binding", line, col);
        var edits = result!.Changes![DocumentUri.From(Uri)].ToList();
        edits.Should().OnlyContain(e => e.NewText == newName);
        return edits.Select(e => (e.Range.Start.Line, e.Range.Start.Character, e.Range.End.Character)).ToArray();
    }

    private System.Collections.Generic.List<RawToken> TokensOf(string source)
    {
        var parsed = _api.Parse(source);
        parsed.Success.Should().BeTrue();
        var tokens = new System.Collections.Generic.List<RawToken>();
        CollectTokens(parsed.Ast!.Body, tokens);
        return tokens;
    }

    private async Task<string[]> KeywordCompletionsAsync(string source, int line, int col)
    {
        _workspace.OpenDocument(Uri, source, 1);
        var list = await CompleteAsync(line, col);
        list.Should().Contain(i => i.Kind != CompletionItemKind.Keyword,
            "positive control: scope completion answers at {0}:{1}", line, col);
        return list.Where(i => i.Kind == CompletionItemKind.Keyword).Select(i => i.Label).ToArray();
    }

    private async Task<CompletionList> CompleteAsync(int line, int col)
        => await new SharpyCompletionHandler(_languageService, _api).Handle(
            new CompletionParams
            {
                TextDocument = new TextDocumentIdentifier(Uri),
                Position = new Position(line, col),
                Context = new CompletionContext { TriggerKind = CompletionTriggerKind.Invoked },
            },
            CancellationToken.None);
}
