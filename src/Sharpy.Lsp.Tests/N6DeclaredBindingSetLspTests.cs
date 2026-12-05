using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Lsp.Handlers;
using Xunit;

namespace Sharpy.Lsp.Tests;

/// <summary>
/// plan-4f7aad T11, #2424 c16: rename and references on a name under <c>global x</c> /
/// <c>nonlocal x</c> reach the declared outer binding and every occurrence of it — the declaration,
/// each store and read in the declaring function, the outer binding and its own reads — and never
/// another binding of the spelling. Every store under the declaration rebinds the declared binding
/// itself, so its binding chain branches (one branch per store); before the fix the binding set
/// followed one branch and left a store under the old name (c16: <c>global x; x = 2; x = 3</c>).
/// </summary>
/// <remarks>
/// <para>
/// The nearer axis mirrors <c>N6Nearer</c> (<c>NameResolutionDifferentialTests.N6Consumers.cs</c>,
/// which this assembly cannot reference) as a literal list, each rendered as the generator renders
/// it: None, Local, OtherTypedLocal, UnassignedLocal, LocalDef, LocalConst, LocalComputedConst,
/// LocalLet, InParameter, Parameter, and the construct targets ForTarget, ExceptTarget, WithTarget,
/// MatchCapture, AsPatternCapture, OutLetTarget. LaterLocal is left out: R-SZ refuses it (SPY0623),
/// so it has no analysis to navigate.
/// </para>
/// <para>
/// Under <c>global x</c> the nearer binding is the holder's, between the module and the declaring
/// def (the generator's shape). Under <c>nonlocal x</c> a binding in a function between would BE
/// the declared one (python's nonlocal names the nearest enclosing binding; the checker's
/// <c>FindNonlocalBinding</c>), so the axis binding sits in a sibling function of the declaring
/// def, and the module binds the spelling too.
/// </para>
/// </remarks>
public class N6DeclaredBindingSetLspTests : IDisposable
{
    private const string Uri = "file:///n6-binding-set.spy";

    /// <summary>The <c>N6Nearer</c> values this matrix renders (see the remarks).</summary>
    public static readonly string[] NearerValues =
    {
        "None", "Local", "OtherTypedLocal", "UnassignedLocal", "LocalDef", "LocalConst", "LocalComputedConst",
        "LocalLet", "InParameter", "Parameter", "ForTarget", "ExceptTarget", "WithTarget", "MatchCapture",
        "AsPatternCapture", "OutLetTarget",
    };

    /// <summary>Where the cursor sits: each names a tagged line of the declared binding.</summary>
    public static readonly string[] Cursors = { "declaration", "firstStore", "secondStore", "read", "outerBinding" };

    private static readonly Regex NameToken = new(@"(?<![A-Za-z0-9_])x(?![A-Za-z0-9_])", RegexOptions.Compiled);

    private readonly CompilerApi _api = new();
    private readonly SharpyWorkspace _workspace;
    private readonly LanguageService _languageService;

    public N6DeclaredBindingSetLspTests()
    {
        _workspace = new SharpyWorkspace(_api, NullLogger<SharpyWorkspace>.Instance);
        _languageService = new LanguageService(_workspace, _api, NullLogger<LanguageService>.Instance);
    }

    public void Dispose()
    {
        _languageService.Dispose();
        _workspace.Dispose();
    }

    // ── The program ─────────────────────────────────────────────────────────

    /// <summary>A source line and, when it holds an occurrence of <c>x</c>, whose occurrence it is:
    /// <c>D</c> the declared binding, <c>N</c> the nearer binding, <c>M</c> the module's (nonlocal
    /// only); a role after the colon names a cursor.</summary>
    private sealed record SourceLine(string Text, string? Tag = null);

    private sealed record Probe(string Source, IReadOnlyList<(int Line, int Col, string Tag)> Occurrences)
    {
        public (int Line, int Col)[] Of(string binding) => Occurrences
            .Where(o => o.Tag == binding || o.Tag.StartsWith(binding + ":", StringComparison.Ordinal))
            .Select(o => (o.Line, o.Col)).ToArray();

        public (int Line, int Col) At(string tag) => Occurrences
            .Where(o => o.Tag == tag).Select(o => (o.Line, o.Col)).Single();

        public bool Has(string tag) => Occurrences.Any(o => o.Tag == tag);
    }

    private static Probe Build(IEnumerable<SourceLine> lines)
    {
        var all = lines.ToList();
        var occurrences = new System.Collections.Generic.List<(int, int, string)>();
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Tag is not { } tag)
                continue;
            var matches = NameToken.Matches(all[i].Text);
            matches.Count.Should().Be(1, "a tagged line holds one occurrence of `x`: {0}", all[i].Text);
            occurrences.Add((i, matches[0].Index, tag));
        }

        return new Probe(string.Join("\n", all.Select(l => l.Text)) + "\n", occurrences);
    }

    private static IEnumerable<SourceLine> Indent(IEnumerable<SourceLine> lines, int by)
        => lines.Select(l => l with { Text = new string(' ', by) + l.Text });

    private static bool IsParameter(string nearer) => nearer is "Parameter" or "InParameter";

    /// <summary>The helpers a nearer binding needs at module level.</summary>
    private static IEnumerable<SourceLine> Helpers(string nearer) => nearer switch
    {
        "WithTarget" => new SourceLine[]
        {
            new("class CM:"), new("    def __enter__(self) -> int:"), new("        return 7"),
            new("    def __exit__(self) -> None:"), new("        pass"),
        },
        "OutLetTarget" => new SourceLine[] { new("def f0(v: out int) -> None:"), new("    v = 15") },
        "LocalComputedConst" => new SourceLine[] { new("def eleven() -> int:"), new("    return 11") },
        _ => Array.Empty<SourceLine>(),
    };

    /// <summary>The function's parameter list for a parameter nearer, and the argument a call passes.</summary>
    private static (string Parameters, string Argument) ParameterOf(string nearer) => nearer switch
    {
        "Parameter" => ("x: int", "21"),
        "InParameter" => ("x: in int", "21"),
        _ => ("", ""),
    };

    /// <summary>The nearer binding's lines ahead of the rest of the function (a construct target wraps
    /// the rest at its block's indent), the read of it after the rest (null: none), and whether the
    /// binding occurrence is a line here (a parameter's is the header's).</summary>
    private static (SourceLine[] Head, int Indent, string? Read) NearerOf(string nearer) => nearer switch
    {
        "None" => (Array.Empty<SourceLine>(), 0, "print(x)"),
        "Local" => (new[] { new SourceLine("x: int = 13", "N") }, 0, "print(x)"),
        "OtherTypedLocal" => (new[] { new SourceLine("x: str = \"near\"", "N") }, 0, "print(x)"),
        "UnassignedLocal" => (new[] { new SourceLine("x: int", "N") }, 0, null),
        "LocalDef" => (new[] { new SourceLine("def x() -> int:", "N"), new SourceLine("    return 7") }, 0, "print(x())"),
        "LocalConst" => (new[] { new SourceLine("const x: int = 27", "N") }, 0, "print(x)"),
        "LocalComputedConst" => (new[] { new SourceLine("const x: int = eleven()", "N") }, 0, "print(x)"),
        "LocalLet" => (new[] { new SourceLine("let x = 13", "N") }, 0, "print(x)"),
        "InParameter" or "Parameter" => (Array.Empty<SourceLine>(), 0, "print(x)"),
        "ForTarget" => (new[] { new SourceLine("for x in [13]:", "N") }, 4, "print(x)"),
        "ExceptTarget" => (new[]
        {
            new SourceLine("try:"), new SourceLine("    raise ValueError(\"v\")"), new SourceLine("except ValueError as x:", "N"),
        }, 4, "print(x)"),
        "WithTarget" => (new[] { new SourceLine("with CM() as x:", "N") }, 4, "print(x)"),
        "MatchCapture" => (new[] { new SourceLine("match 13:"), new SourceLine("    case x:", "N") }, 8, "print(x)"),
        "AsPatternCapture" => (new[] { new SourceLine("match 13:"), new SourceLine("    case 13 as x:", "N") }, 8, "print(x)"),
        "OutLetTarget" => (new[] { new SourceLine("f0(out let x)", "N") }, 0, "print(x)"),
        _ => throw new ArgumentOutOfRangeException(nameof(nearer), nearer, "not a mirrored N6Nearer value"),
    };

    /// <summary>The function body that holds the nearer binding: its lines, then <paramref name="rest"/>
    /// inside the construct's block, then the read of the nearer binding (<paramref name="readTag"/>;
    /// with no nearer binding the read is of the binding the holder sees).</summary>
    private static IEnumerable<SourceLine> NearerBody(string nearer, IEnumerable<SourceLine> rest, string noNearerReadTag)
    {
        var (head, indent, read) = NearerOf(nearer);
        var tail = rest.ToList();
        if (read != null)
            tail.Add(new SourceLine(read, nearer == "None" ? noNearerReadTag : "N:read"));
        return head.Concat(Indent(tail, indent));
    }

    /// <summary>The declaring def's statements: the declaration, two stores, a read.</summary>
    private static SourceLine[] DeclaringBody(string keyword, bool declared) => declared
        ? new[]
        {
            new SourceLine($"{keyword} x", "D:declaration"), new SourceLine("x = 2", "D:firstStore"),
            new SourceLine("x = 3", "D:secondStore"), new SourceLine("print(x)", "D:read"),
        }
        : new[] { new SourceLine("print(x)", "N:innerRead") };

    /// <summary>
    /// <c>global</c>: the module binds <c>x</c>; <c>holder</c> binds the nearer spelling, then nests
    /// <c>inner</c>, which declares <c>global x</c>, stores it twice and reads it; <c>main</c> reads
    /// the module's <c>x</c> after the holder ran. Undeclared (<paramref name="declared"/> false),
    /// <c>inner</c> only reads, the nearer binding.
    /// </summary>
    private static Probe GlobalProgram(string nearer, bool declared)
    {
        var (parameters, argument) = ParameterOf(nearer);
        var rest = new System.Collections.Generic.List<SourceLine> { new("def inner() -> None:") };
        rest.AddRange(Indent(DeclaringBody("global", declared), 4));
        rest.Add(new SourceLine("inner()"));

        var lines = new System.Collections.Generic.List<SourceLine> { new("x: int = 1", "D:outerBinding") };
        lines.AddRange(Helpers(nearer));
        lines.Add(new SourceLine($"def holder({parameters}) -> None:", IsParameter(nearer) ? "N" : null));
        lines.AddRange(Indent(NearerBody(nearer, rest, noNearerReadTag: "D"), 4));
        lines.Add(new SourceLine("def main():"));
        lines.Add(new SourceLine($"    holder({argument})"));
        lines.Add(new SourceLine("    print(x)", "D"));
        return Build(lines);
    }

    /// <summary>
    /// <c>nonlocal</c>: the module binds <c>x</c>; <c>outer</c> binds its own <c>x</c>, nests
    /// <c>peer</c> (which binds the nearer spelling and reads it) and <c>inner</c>, which declares
    /// <c>nonlocal x</c>, stores it twice and reads it; <c>outer</c> reads its <c>x</c> after both
    /// ran, <c>main</c> the module's.
    /// </summary>
    private static Probe NonlocalProgram(string nearer)
    {
        var (parameters, argument) = ParameterOf(nearer);
        var lines = new System.Collections.Generic.List<SourceLine> { new("x: int = 100", "M") };
        lines.AddRange(Helpers(nearer));
        lines.Add(new SourceLine("def outer() -> None:"));
        lines.Add(new SourceLine("    x: int = 1", "D:outerBinding"));
        lines.Add(new SourceLine($"    def peer({parameters}) -> None:", IsParameter(nearer) ? "N" : null));
        var peerBody = NearerBody(nearer, Array.Empty<SourceLine>(), noNearerReadTag: "D").ToList();
        if (peerBody.Count == 0)
            peerBody.Add(new SourceLine("pass"));
        lines.AddRange(Indent(peerBody, 8));
        lines.Add(new SourceLine("    def inner() -> None:"));
        lines.AddRange(Indent(DeclaringBody("nonlocal", declared: true), 8));
        lines.Add(new SourceLine("    inner()"));
        lines.Add(new SourceLine($"    peer({argument})"));
        lines.Add(new SourceLine("    print(x)", "D"));
        lines.Add(new SourceLine("def main():"));
        lines.Add(new SourceLine("    outer()"));
        lines.Add(new SourceLine("    print(x)", "M"));
        return Build(lines);
    }

    private static Probe ProgramOf(string declaration, string nearer)
        => declaration == "global" ? GlobalProgram(nearer, declared: true) : NonlocalProgram(nearer);

    // ── The matrix ──────────────────────────────────────────────────────────

    /// <summary>
    /// Cells whose program the checker refuses today for a reason of its own, not the language
    /// server's: <c>global x; x = 2</c> in a def nested under an <c>in</c> parameter <c>x</c> is
    /// SPY0390 — store validation reads the nearer binding's mutability (#2424 c5, plan-4f7aad T3).
    /// They run in <see cref="PendingStoreValidationCells"/>, skipped until T3 lands.
    /// </summary>
    private static bool AwaitsStoreValidation(string declaration, string nearer)
        => declaration == "global" && nearer == "InParameter";

    private static TheoryData<string, string, string> CellsWhere(bool pending)
    {
        var data = new TheoryData<string, string, string>();
        foreach (var declaration in new[] { "global", "nonlocal" })
        {
            foreach (var nearer in NearerValues.Where(n => AwaitsStoreValidation(declaration, n) == pending))
            {
                foreach (var cursor in Cursors)
                    data.Add(declaration, nearer, cursor);
            }
        }

        return data;
    }

    public static TheoryData<string, string, string> Matrix() => CellsWhere(pending: false);

    public static TheoryData<string, string, string> PendingMatrix() => CellsWhere(pending: true);

    public static TheoryData<string, string> Programs()
    {
        var data = new TheoryData<string, string>();
        foreach (var declaration in new[] { "global", "nonlocal" })
        {
            foreach (var nearer in NearerValues.Where(n => !AwaitsStoreValidation(declaration, n)))
                data.Add(declaration, nearer);
        }

        return data;
    }

    /// <summary>The matrix's precondition: every program is valid N6, so the navigation answers from a
    /// clean analysis.</summary>
    [Theory]
    [MemberData(nameof(Programs))]
    public void Program_AnalyzesClean(string declaration, string nearer)
    {
        var program = ProgramOf(declaration, nearer);
        var analysis = _api.Analyze(program.Source);
        analysis.Success.Should().BeTrue(
            "the {0} program over a {1} nearer binding is valid N6: {2}\n{3}", declaration, nearer,
            string.Join("; ", analysis.Diagnostics.Select(d => $"{d.Code} {d.Message}")), program.Source);
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public Task References_FromTheDeclaredName_ItsUsesAndItsBinding_AreTheDeclaredBindingsOccurrences(
        string declaration, string nearer, string cursor)
        => AssertReferencesAreTheDeclaredBindings(declaration, nearer, cursor);

    [Theory]
    [MemberData(nameof(Matrix))]
    public Task Rename_FromTheDeclaredName_ItsUsesAndItsBinding_RewritesEveryOccurrence_AndNoOther(
        string declaration, string nearer, string cursor)
        => AssertRenameRewritesTheDeclaredBindings(declaration, nearer, cursor);

    /// <summary>The matrix's cells over an <c>in</c> parameter nearer binding, which wait on the
    /// checker (<see cref="AwaitsStoreValidation"/>).</summary>
    [Theory(Skip = "plan-4f7aad T3 (#2424 c5): `global x; x = 2` under a nearer `in` parameter is SPY0390; un-skip when T3 lands")]
    [MemberData(nameof(PendingMatrix))]
    public async Task PendingStoreValidationCells(string declaration, string nearer, string cursor)
    {
        var program = ProgramOf(declaration, nearer);
        _api.Analyze(program.Source).Success.Should().BeTrue("the program is valid N6 once store validation reads the declared binding");
        await AssertReferencesAreTheDeclaredBindings(declaration, nearer, cursor);
        await AssertRenameRewritesTheDeclaredBindings(declaration, nearer, cursor);
    }

    private async Task AssertReferencesAreTheDeclaredBindings(string declaration, string nearer, string cursor)
    {
        var program = ProgramOf(declaration, nearer);
        var (line, col) = program.At("D:" + cursor);

        var refs = await ReferencesAsync(program.Source, line, col);

        refs.Should().BeEquivalentTo(program.Of("D"),
            "references at the {0} under `{1} x` over a {2} nearer binding are the declared binding's: its "
            + "declaration, `{1} x`, both stores and the read under it, and its own reads; never the nearer "
            + "binding's\n{3}", cursor, declaration, nearer, program.Source);
    }

    private async Task AssertRenameRewritesTheDeclaredBindings(string declaration, string nearer, string cursor)
    {
        var program = ProgramOf(declaration, nearer);
        var (line, col) = program.At("D:" + cursor);

        var edits = await RenameAsync(program.Source, line, col, "renamed");

        edits.Should().BeEquivalentTo(program.Of("D").Select(o => (o.Line, o.Col, o.Col + 1)),
            "rename at the {0} under `{1} x` over a {2} nearer binding rewrites the declared binding's "
            + "occurrences, every store included, and leaves the nearer binding's alone\n{3}",
            cursor, declaration, nearer, program.Source);
    }

    /// <summary>
    /// The same input's positive control for the matrix's absence: references on the nearer binding's
    /// own read find the nearer binding (its binding and that read), and nothing of the declared one.
    /// </summary>
    [Theory]
    [MemberData(nameof(Programs))]
    public async Task References_FromTheNearerRead_OnTheSameInput_AreTheNearerBindings(string declaration, string nearer)
    {
        var program = ProgramOf(declaration, nearer);
        if (!program.Has("N:read"))
            return; // None reads the declared binding (in the matrix); an unassigned local has no read.

        var (line, col) = program.At("N:read");
        var refs = await ReferencesAsync(program.Source, line, col);

        refs.Should().BeEquivalentTo(program.Of("N"),
            "the nearer {0} binding's read is its own occurrence\n{1}", nearer, program.Source);
    }

    /// <summary>The farther binding of the spelling (nonlocal's module <c>x</c>) keeps its own occurrences.</summary>
    [Theory]
    [MemberData(nameof(NonlocalNearers))]
    public async Task References_FromTheModuleBinding_UnderNonlocal_AreTheModulesOnly(string nearer)
    {
        var program = NonlocalProgram(nearer);
        var (line, col) = program.Of("M")[0];

        var refs = await ReferencesAsync(program.Source, line, col);

        refs.Should().BeEquivalentTo(program.Of("M"), "the module's `x` is not the one `nonlocal x` names\n{0}", program.Source);
    }

    public static TheoryData<string> NonlocalNearers()
    {
        var data = new TheoryData<string>();
        foreach (var nearer in NearerValues)
            data.Add(nearer);
        return data;
    }

    /// <summary>
    /// The positive control the task names: with no declaration, <c>inner</c>'s read is the nearer
    /// binding's (N1-innermost), and references on it find the nearer binding — its declaration, that
    /// read and the holder's — and nothing of the module's. An unassigned nearer local is left out:
    /// the undeclared read of it is refused (N5).
    /// </summary>
    [Theory]
    [MemberData(nameof(UndeclaredNearers))]
    public async Task References_WithNoDeclaration_FromTheInnerRead_AreTheNearerBindings(string nearer)
    {
        var program = GlobalProgram(nearer, declared: false);
        var analysis = _api.Analyze(program.Source);
        analysis.Success.Should().BeTrue(
            "the undeclared program over a {0} nearer binding is valid: {1}\n{2}", nearer,
            string.Join("; ", analysis.Diagnostics.Select(d => $"{d.Code} {d.Message}")), program.Source);

        var (line, col) = program.At("N:innerRead");
        var refs = await ReferencesAsync(program.Source, line, col);

        var expected = nearer == "None" ? program.Of("D").Append(program.At("N:innerRead")) : program.Of("N");
        refs.Should().BeEquivalentTo(expected,
            "with no declaration `inner` reads the nearest binding, the {0} one\n{1}", nearer, program.Source);
    }

    public static TheoryData<string> UndeclaredNearers()
    {
        var data = new TheoryData<string>();
        foreach (var nearer in NearerValues.Where(n => n is not ("UnassignedLocal" or "LocalDef")))
            data.Add(nearer);
        return data;
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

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
}
