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

    /// <summary>The store precedes the <c>nonlocal</c> def, so its <c>RemoveNone</c> admission stands (the declaration is not yet resolved there);
    /// the read after the def is the declared binding's and keeps the declared type, so the reset's <c>None</c> prints (python <c>None</c>, <c>6</c>).</summary>
    [Fact]
    public void NonlocalDeclaredAfterAPayloadStore_ReadKeepsTheDeclaredType()
    {
        var result = CompileAndExecute(
            "def main() -> None:\n    x: int? = Some(3)\n    y: int = 0\n    if x is not None:\n        x, y = 5, 6\n        def reset() -> None:\n"
            + "            nonlocal x\n            x = None()\n        reset()\n        print(x)\n    print(y)\n");
        result.Success.Should().BeTrue(result.FailureSummary());
        result.StandardOutput.Trim().ReplaceLineEndings("\n").Should().Be("None\n6");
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
