using FluentAssertions;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-4f7aad T5 (D3, R-TA): a binding some function declares <c>global</c> / <c>nonlocal</c> is never narrowed — "a read keeps the declared
/// type, and the user binds a local to narrow". The name-resolution sweep's R-TA cells hold the run-time half (a narrowed read after a call that
/// stores <c>None</c> through the declaration prints <c>None</c>); these cells hold the two halves no sweep cell reaches:
/// <list type="bullet">
/// <item>the read's TYPE: under <c>if x is not None:</c> a declared <c>int | None</c> is still <c>int | None</c>, so it does not fit an <c>int</c>
/// slot (SPY0220); the undeclared control narrows and runs;</item>
/// <item>the store arm's <c>RemoveNone</c> admission (<c>HasRemoveNoneFact</c>): under the fact a bare payload stored into an undeclared
/// <c>T?</c> re-wraps and runs; into a declared one it is judged as an un-narrowed store is (SPY0604) — the plain store, the walrus and the
/// tuple element, each the site's own gate.</item>
/// </list>
/// Each refusal is R-TA's, by direction (contract §3), measured @ 3a256e0bf: every declared cell ran with python's value (3, or 5) except the
/// tuple element, an ICE (SPY0908 CS0029). The run cell: a tuple-element store under the fact, ahead of the <c>nonlocal</c> def that resets it,
/// threw (Called Unwrap on empty Optional) and prints python's <c>None</c>. Python twins measured with CPython 3.15.2 (<c>T?</c> spelled as its
/// value: python has no <c>Some</c>).
/// </summary>
public class DeclaredBindingNarrowingTests : IntegrationTestBase
{
    public DeclaredBindingNarrowingTests(ITestOutputHelper output) : base(output) { }

    /// <summary>A declared binding read under its narrowing test, into a slot of the payload type: the read keeps the declared type.</summary>
    public static IEnumerable<object[]> DeclaredReadKeepsTheDeclaredType => new[]
    {
        new object[] { "global",
            "x: int | None = 3\n\ndef reset() -> None:\n    global x\n    x = None\n\ndef main() -> None:\n    if x is not None:\n        y: int = x\n        print(y)\n" },
        new object[] { "nonlocal",
            "def main() -> None:\n    x: int | None = 3\n    def reset() -> None:\n        nonlocal x\n        x = None\n    if x is not None:\n        y: int = x\n        print(y)\n" },
    };

    [Theory]
    [MemberData(nameof(DeclaredReadKeepsTheDeclaredType))]
    public void DeclaredBinding_NarrowedRead_KeepsTheDeclaredType(string declaration, string source)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeFalse(declaration);
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0220", $"{declaration}: {result.FailureSummary()}");
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", declaration);
    }

    /// <summary>The positive control: no function declares <c>x</c>, so the test narrows it and the read fits the <c>int</c> slot (python <c>3</c>).</summary>
    [Fact]
    public void UndeclaredBinding_NarrowedRead_IsThePayload()
    {
        var result = CompileAndExecute("def main() -> None:\n    x: int | None = 3\n    if x is not None:\n        y: int = x\n        print(y)\n");
        result.Success.Should().BeTrue(result.FailureSummary());
        result.StandardOutput.Trim().Should().Be("3");
    }

    /// <summary>A wrapped store under the fact precedes the <c>nonlocal</c> def; the read after the def is the declared binding's and keeps the
    /// declared type, so the reset's <c>None</c> prints (python <c>None</c>, <c>6</c>).</summary>
    [Fact]
    public void NonlocalDeclaredAfterAStore_ReadKeepsTheDeclaredType()
    {
        var result = CompileAndExecute(
            "def main() -> None:\n    x: int? = Some(3)\n    y: int = 0\n    if x is not None:\n        x, y = Some(5), 6\n        def reset() -> None:\n"
            + "            nonlocal x\n            x = None()\n        reset()\n        print(x)\n    print(y)\n");
        result.Success.Should().BeTrue(result.FailureSummary());
        result.StandardOutput.Trim().ReplaceLineEndings("\n").Should().Be("None\n6");
    }

    /// <summary>R-TA holds whichever way the declaring def is spelled: a bare payload stored under the fact AHEAD of the <c>nonlocal</c> def is judged
    /// as it is behind it (<see cref="PayloadStores"/>' <c>assignment-nonlocal</c>: a def ahead of the store), SPY0604. By direction (contract §3): @ 960908439 it ran
    /// <c>None</c> / <c>6</c> (python the same), its admission resting on the def not yet being reached (the independent review of #2836).</summary>
    [Fact]
    public void NonlocalDeclaredAfterAPayloadStore_IsJudgedAsDeclared()
    {
        var result = CompileAndExecute(
            "def main() -> None:\n    x: int? = Some(3)\n    y: int = 0\n    if x is not None:\n        x, y = 5, 6\n        def reset() -> None:\n"
            + "            nonlocal x\n            x = None()\n        reset()\n        print(x)\n    print(y)\n");
        result.Success.Should().BeFalse();
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0604", result.FailureSummary());
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908");
    }

    /// <summary>
    /// A reader checked before the <c>nonlocal</c> def is reached — a sibling def spelled first, a loop body above the def — reads the declared
    /// binding, never narrowed (the independent review of #2836: @ 960908439 both threw InvalidOperationException). Python (CPython 3.15.2) prints
    /// <c>None</c>, and <c>5</c> then <c>None</c>. A def between that declares the name <c>nonlocal</c> passes it on.
    /// </summary>
    public static IEnumerable<object[]> ReadersAheadOfTheNonlocalDef => new[]
    {
        new object[] { "sibling-def",
            "def main() -> None:\n    x: int | None = 5\n    def check(cb: () -> None) -> None:\n        if x is not None:\n            cb()\n            print(x)\n"
            + "    def reset() -> None:\n        nonlocal x\n        x = None\n    check(reset)\n", "None" },
        new object[] { "loop-body",
            "def main() -> None:\n    x: int | None = 5\n    callbacks: list[() -> None] = []\n    for i in range(2):\n        if x is not None:\n"
            + "            for c in callbacks:\n                c()\n            print(x)\n        def reset() -> None:\n            nonlocal x\n            x = None\n"
            + "        callbacks.append(reset)\n", "5\nNone" },
        new object[] { "through-a-nonlocal-def",
            "def main() -> None:\n    x: int | None = 5\n    def check(cb: () -> None) -> None:\n        if x is not None:\n            cb()\n            print(x)\n"
            + "    def outer() -> () -> None:\n        nonlocal x\n        def reset() -> None:\n            nonlocal x\n            x = None\n        return reset\n"
            + "    check(outer())\n", "None" },
    };

    [Theory]
    [MemberData(nameof(ReadersAheadOfTheNonlocalDef))]
    public void ReaderAheadOfTheNonlocalDef_ReadsTheDeclaredBinding(string shape, string source, string expected)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeTrue($"{shape}: {result.FailureSummary()}");
        result.StandardOutput.Trim().ReplaceLineEndings("\n").Should().Be(expected, shape);
    }

    /// <summary>
    /// The second review of #2836: the never-narrowed answer for a reader ahead of the <c>nonlocal</c> def is the binding of the function's
    /// own scope — the one such a def can name — never a comprehension target or a block's binding of the same spelling, which still
    /// narrow (@ 98d17339e both were refused: SPY0222, SPY0220; python <c>[2, 1, 4]</c> / <c>None</c>; the block cell has no twin, block
    /// scoping being Sharpy's). And a def between that binds the name only in a block passes the <c>nonlocal</c> on, as
    /// <c>FindNonlocalBinding</c> does, so the reader ahead reads the declared binding (@ 98d17339e: InvalidOperationException). Python
    /// prints <c>5</c> / <c>3</c> for those two: its <c>for</c> and loop-body declaration bind the def between's own <c>x</c>, where
    /// Sharpy's are block-scoped (#2425), so python's program means another thing and Sharpy's <c>nonlocal</c> writes main's <c>x</c>.
    /// </summary>
    public static IEnumerable<object[]> NestedNonlocalScopeCells => new[]
    {
        new object[] { "comprehension-target-narrows",
            "def main() -> None:\n    x: int | None = 5\n    xs: list[int | None] = [1, None, 3]\n"
            + "    ys: list[int] = [(x if x is not None else 0) + 1 for x in xs]\n    print(ys)\n"
            + "    def reset() -> None:\n        nonlocal x\n        x = None\n    reset()\n    print(x)\n", "[2, 1, 4]\nNone" },
        new object[] { "block-binding-narrows",
            "def main() -> None:\n    x: int | None = 5\n    def f() -> None:\n        for i in range(1):\n            x: int | None = 4\n"
            + "            if x is not None:\n                y: int = x\n                print(y)\n        def reset() -> None:\n            nonlocal x\n"
            + "            x = None\n        reset()\n    f()\n    print(x)\n", "4\nNone" },
        new object[] { "for-target-between-passes-on",
            "def main() -> None:\n    x: int | None = 3\n    def check(cb: () -> None) -> None:\n        if x is not None:\n            cb()\n            print(x)\n"
            + "    def middle() -> None:\n        for x in range(1):\n            pass\n        def inner() -> None:\n            nonlocal x\n            x = None\n"
            + "        check(inner)\n    middle()\n", "None" },
        new object[] { "block-declaration-between-passes-on",
            "def main() -> None:\n    x: int | None = 5\n    def check(cb: () -> None) -> None:\n        if x is not None:\n            cb()\n            print(x)\n"
            + "    def f() -> () -> None:\n        for i in range(1):\n            x: int | None = 3\n        def reset() -> None:\n            nonlocal x\n"
            + "            x = None\n        return reset\n    check(f())\n", "None" },
    };

    [Theory]
    [MemberData(nameof(NestedNonlocalScopeCells))]
    public void NestedNonlocal_NamesOnlyTheBindingItsDefSees(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
        result.StandardOutput.Trim().ReplaceLineEndings("\n").Should().Be(expected, cell);
    }

    /// <summary>A <c>nonlocal</c> its own verdict refuses — over a <c>let</c> (SPY0225), over the def's own parameter (SPY0623) — un-narrows
    /// nothing: its refusal is the one error, with no SPY0220 on the enclosing function's narrowed read (@ 98d17339e: + SPY0220).</summary>
    [Theory]
    [InlineData("let", "    let x: int | None = 3\n", "    def inner() -> None:\n        nonlocal x\n        print(x)\n    inner()\n", "SPY0225")]
    [InlineData("own-parameter", "    x: int | None = 3\n", "    def inner(x: int) -> None:\n        nonlocal x\n        print(x)\n    inner(1)\n", "SPY0623")]
    public void RefusedNestedNonlocal_UnNarrowsNothing(string cell, string binding, string def, string code)
    {
        var result = CompileAndExecute("def main() -> None:\n" + binding + "    if x is not None:\n        y: int = x\n        print(y)\n" + def);
        result.Success.Should().BeFalse(cell);
        result.RawDiagnostics.Where(d => d.Severity == Sharpy.Compiler.Diagnostics.CompilerDiagnosticSeverity.Error).Select(d => d.Code)
            .Should().Equal(new[] { code }, $"{cell}: {result.FailureSummary()}");
    }

    /// <summary>The positive control: a def between binds its own <c>x</c> (a parameter, a local), so the nested <c>nonlocal x</c> names that one
    /// and the outer <c>x</c> still narrows into an <c>int</c> slot (python <c>3</c>).</summary>
    [Theory]
    [InlineData("parameter", "    def middle(x: int) -> None:\n")]
    [InlineData("local", "    def middle() -> None:\n        x: int = 1\n")]
    public void NonlocalOfABindingBetween_LeavesTheOuterBindingNarrowed(string binder, string middle)
    {
        var result = CompileAndExecute(
            "def main() -> None:\n    x: int | None = 3\n    if x is not None:\n        y: int = x\n        print(y)\n" + middle
            + "        def inner() -> None:\n            nonlocal x\n            x = 2\n        inner()\n    middle" + (binder == "parameter" ? "(1)" : "()") + "\n");
        result.Success.Should().BeTrue($"{binder}: {result.FailureSummary()}");
        result.StandardOutput.Trim().Should().Be("3", binder);
    }

    /// <summary>A bare payload stored under <c>x is not None</c>: one cell per <c>HasRemoveNoneFact</c> store site, declared and undeclared.</summary>
    public static IEnumerable<object[]> PayloadStores => new[]
    {
        new object[] { "assignment-global",
            "x: int? = Some(3)\n\ndef f() -> None:\n    global x\n    if x is not None:\n        x = 5\n    print(x)\n\ndef main() -> None:\n    f()\n",
            "def main() -> None:\n    x: int? = Some(3)\n    if x is not None:\n        x = 5\n    print(x)\n" },
        new object[] { "assignment-nonlocal",
            "def main() -> None:\n    x: int? = Some(3)\n    def reset() -> None:\n        nonlocal x\n        x = None()\n    if x is not None:\n        x = 5\n    print(x)\n",
            "def main() -> None:\n    x: int? = Some(3)\n    if x is not None:\n        x = 5\n    print(x)\n" },
        new object[] { "walrus-global",
            "x: int? = Some(3)\n\ndef f() -> None:\n    global x\n    if x is not None:\n        print((x := 5))\n\ndef main() -> None:\n    f()\n",
            "def main() -> None:\n    x: int? = Some(3)\n    if x is not None:\n        print((x := 5))\n" },
        new object[] { "tuple-element-global",
            "x: int? = Some(3)\n\ndef f() -> None:\n    global x\n    y: int = 0\n    if x is not None:\n        x, y = 5, 6\n    print(x)\n\ndef main() -> None:\n    f()\n",
            "def main() -> None:\n    x: int? = Some(3)\n    y: int = 0\n    if x is not None:\n        x, y = 5, 6\n    print(x)\n" },
    };

    [Theory]
    [MemberData(nameof(PayloadStores))]
    public void DeclaredBinding_PayloadStoreUnderRemoveNone_IsAnUnnarrowedStore(string cell, string declared, string undeclared)
    {
        _ = undeclared;
        var result = CompileAndExecute(declared);
        result.Success.Should().BeFalse(cell);
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0604", $"{cell}: {result.FailureSummary()}");
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", cell);
    }

    /// <summary>The positive control of each store site: no function declares <c>x</c>, so the payload re-wraps under the fact (python <c>5</c>).</summary>
    [Theory]
    [MemberData(nameof(PayloadStores))]
    public void UndeclaredBinding_PayloadStoreUnderRemoveNone_Runs(string cell, string declared, string undeclared)
    {
        _ = declared;
        var result = CompileAndExecute(undeclared);
        result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
        result.StandardOutput.Trim().Should().Be("5", cell);
    }
}
