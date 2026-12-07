using FluentAssertions;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-4f7aad T9, the escaped identity (#2424 c7–c10; the owner's "Fold into P79b (Recommended)", #2424 comment 7424075320): the
/// hand matrix declaration × use × module spelling, each bare or escaped (8 cells), and the folded cell (no declaration, a bare read,
/// an escaped module binding). The rule is #1281's, decided once: a bare spelling never names a backtick-escaped binding (it is the
/// builtin's, or nothing), and an escaped spelling names the user's binding however it was declared (quoting). So a bare
/// <c>global sum</c> over an escaped module <c>`sum`</c> names no binding (SPY0623, as <c>global foo</c> over <c>`foo`</c> does,
/// c10); under <c>global `sum`</c> the declaration's record (<c>N6Declaration.BareSpellingReaches</c>) says a bare <c>sum</c> is the
/// builtin, which as a value is SPY0336 — the folded cell's verdict, and what <c>print(sum)</c> gives with no module binding at all.
/// Measured @ 9b9abffff (before): the three bare reads of an escaped binding were SPY0908 CS8917 (the value-position overload check
/// read the walk's escaped <c>int</c>, the emitter the builtin's method group), and a bare <c>global sum</c> with an escaped read ran
/// <c>4</c>. The bare-module cells are python's own program (CPython 3.15.2 prints <c>4</c> for each); an escaped spelling has no
/// python twin, so .NET and the escape rule decide those.
/// </summary>
public class N6EscapedIdentityTests : IntegrationTestBase
{
    public N6EscapedIdentityTests(ITestOutputHelper output) : base(output) { }

    private static string Program(bool moduleEscaped, string? declaration, bool useEscaped)
    {
        var module = moduleEscaped ? "`sum`: int = 4" : "sum: int = 4";
        var declare = declaration == null ? "" : $"    {declaration}\n";
        var use = useEscaped ? "print(`sum`)" : "print(sum)";
        return $"{module}\n\ndef f() -> None:\n{declare}    {use}\n\ndef main() -> None:\n    f()\n";
    }

    /// <summary>Module spelling × declaration spelling × use spelling, with the verdict: the printed value, or the one refusal code.</summary>
    public static TheoryData<string, bool, string?, bool, string> Cells => new()
    {
        // The module binding is bare: every spelling reaches it (python's program, `4`).
        { "bare-module/bare-decl/bare-use", false, "global sum", false, "4" },
        { "bare-module/bare-decl/escaped-use", false, "global sum", true, "4" },
        { "bare-module/escaped-decl/bare-use", false, "global `sum`", false, "4" },
        { "bare-module/escaped-decl/escaped-use", false, "global `sum`", true, "4" },
        // The module binding is escaped: a bare declaration names nothing, so it is refused whatever the use.
        { "escaped-module/bare-decl/bare-use", true, "global sum", false, "SPY0623" },
        { "escaped-module/bare-decl/escaped-use", true, "global sum", true, "SPY0623" },
        // An escaped declaration names it; a bare use is the builtin (the record's answer), an escaped use the variable.
        { "escaped-module/escaped-decl/bare-use", true, "global `sum`", false, "SPY0336" },
        { "escaped-module/escaped-decl/escaped-use", true, "global `sum`", true, "4" },
        // The folded cell and its control: no declaration.
        { "escaped-module/no-decl/bare-use", true, null, false, "SPY0336" },
        { "escaped-module/no-decl/escaped-use", true, null, true, "4" },
    };

    [Theory]
    [MemberData(nameof(Cells))]
    public void EscapedIdentity_OneMeaningPerSpelling(string cell, bool moduleEscaped, string? declaration, bool useEscaped, string expected)
    {
        var result = CompileAndExecute(Program(moduleEscaped, declaration, useEscaped));
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", $"{cell}: {result.FailureSummary()}");
        if (expected.StartsWith("SPY", StringComparison.Ordinal))
        {
            result.Success.Should().BeFalse(cell);
            result.RawDiagnostics.Where(d => d.Severity == Sharpy.Compiler.Diagnostics.CompilerDiagnosticSeverity.Error).Select(d => d.Code)
                .Should().Equal(new[] { expected }, $"{cell}: one refusal, nothing cascading from it");
        }
        else
        {
            result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
            result.StandardOutput.Trim().Should().Be(expected, cell);
        }
    }

    /// <summary>
    /// The callee's half (<c>TypeChecker.Expressions.Access.Calls.cs</c>' escape check): under a declaration it reads the record the read
    /// recorded instead of re-deriving the escape from the binding's own flag, which sent an escaped callee over a bare-declared module
    /// callable to the builtin (SPY0908 CS0103 'abs' on the two quoting cells, measured with that check restored on T9's tree). The bare-module cells are python's program (CPython
    /// 3.15.2 prints <c>99</c> for each); a bare call under <c>global `abs`</c> over an escaped binding is the builtin <c>abs</c>.
    /// </summary>
    public static TheoryData<string, bool, string, bool, string> CalleeCells => new()
    {
        { "bare-module/bare-decl/bare-call", false, "global abs", false, "99" },
        { "bare-module/bare-decl/escaped-call", false, "global abs", true, "99" },
        { "bare-module/escaped-decl/bare-call", false, "global `abs`", false, "99" },
        { "bare-module/escaped-decl/escaped-call", false, "global `abs`", true, "99" },
        { "escaped-module/bare-decl/bare-call", true, "global abs", false, "SPY0623" },
        { "escaped-module/escaped-decl/bare-call", true, "global `abs`", false, "1" },
        { "escaped-module/escaped-decl/escaped-call", true, "global `abs`", true, "99" },
    };

    [Theory]
    [MemberData(nameof(CalleeCells))]
    public void EscapedIdentity_TheCalleeReadsTheRecord(string cell, bool moduleEscaped, string declaration, bool callEscaped, string expected)
    {
        var module = moduleEscaped ? "`abs`: (int) -> int = lambda v: v + 100" : "abs: (int) -> int = lambda v: v + 100";
        var call = callEscaped ? "print(`abs`(-1))" : "print(abs(-1))";
        var result = CompileAndExecute($"{module}\n\ndef f() -> None:\n    {declaration}\n    {call}\n\ndef main() -> None:\n    f()\n");
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", $"{cell}: {result.FailureSummary()}");
        if (expected.StartsWith("SPY", StringComparison.Ordinal))
        {
            result.Success.Should().BeFalse(cell);
            result.RawDiagnostics.Where(d => d.Severity == Sharpy.Compiler.Diagnostics.CompilerDiagnosticSeverity.Error).Select(d => d.Code)
                .Should().Equal(new[] { expected }, $"{cell}: one refusal, nothing cascading from it");
        }
        else
        {
            result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
            result.StandardOutput.Trim().Should().Be(expected, cell);
        }
    }

    /// <summary>
    /// <c>global</c> over the module's own escape-declared def (7430743614's SPY0623) keeps the escaped identity: a bare <c>len</c> under it is the
    /// builtin, so the declaration's SPY0623 is the one error, and its steer spells the name as written. @ 960908439 the bare call bound the user's
    /// <c>`len`(s: str)</c> and cascaded SPY0220, and the steer said <c>'len'</c> (the independent review of #2836).
    /// </summary>
    [Fact]
    public void EscapedIdentity_GlobalOverTheModulesOwnEscapedDef_KeepsTheBuiltinForTheBareSpelling()
    {
        var result = CompileAndExecute(
            "def `len`(s: str) -> str:\n    return \"user\"\n\ndef f() -> None:\n    global `len`\n    print(len([1, 2]))\n\ndef main() -> None:\n    f()\n");
        result.Success.Should().BeFalse();
        var errors = result.RawDiagnostics.Where(d => d.Severity == Sharpy.Compiler.Diagnostics.CompilerDiagnosticSeverity.Error).ToList();
        errors.Select(d => d.Code).Should().Equal(new[] { "SPY0623" }, result.FailureSummary());
        errors[0].Message.Should().Contain("Use '`len`' without the declaration");
    }

    /// <summary>Every refusal of a declaration spells its name as written: over an escaped module <c>const</c> the message names
    /// <c>`len`</c>, not <c>len</c> (the second review of #2836, F5: @ 98d17339e it said <c>'global len': 'len' is a constant</c>).</summary>
    [Fact]
    public void EscapedIdentity_ARefusedDeclaration_SpellsTheNameAsWritten()
    {
        var result = CompileAndExecute(
            "const `len`: int = 1\n\ndef f() -> None:\n    global `len`\n    print(`len`)\n\ndef main() -> None:\n    f()\n");
        result.Success.Should().BeFalse();
        result.RawDiagnostics.Should().Contain(d => d.Message.Contains("Cannot declare 'global `len`': '`len`' is a constant"),
            result.FailureSummary());
    }

    /// <summary>The refusals outside <c>ResolveN6Declaration</c> spell the name as written too: the
    /// <c>nonlocal</c>-and-<c>global</c> contradiction, and a declaration at module level or in a type body (the third review
    /// of #2836, R4: @ a799fb2b6 they said <c>len</c>).</summary>
    [Theory]
    [InlineData("contradiction",
        "`len`: int = 1\n\ndef outer() -> None:\n    `len`: int = 2\n\n    def inner() -> None:\n        global `len`\n        nonlocal `len`\n        print(`len`)\n\n    inner()\n\ndef main() -> None:\n    outer()\n",
        "name '`len`' is nonlocal and global")]
    [InlineData("module level",
        "`len`: int = 1\nglobal `len`\n\ndef main() -> None:\n    print(`len`)\n",
        "'global `len`' at module level is refused")]
    [InlineData("type body",
        "`len`: int = 1\n\nclass C:\n    global `len`\n\ndef main() -> None:\n    print(`len`)\n",
        "under 'global `len`'")]
    public void EscapedIdentity_EveryDeclarationRefusal_SpellsTheNameAsWritten(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeFalse(cell);
        result.RawDiagnostics.Should().Contain(d => d.Message.Contains(expected), $"{cell}: {result.FailureSummary()}");
    }
}
