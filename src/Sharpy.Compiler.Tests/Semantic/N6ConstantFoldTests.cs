using FluentAssertions;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// A compile-time fold of a bare name reads the declared binding (plan-4f7aad D2; verify-implementation @ 16c454704):
/// under <c>global x</c> a nearer <c>const x</c> never folds in place of the module binding. The four folds (the
/// <c>/</c> divisor rule, the implicit constant conversion, a constant initializer, a constant bound) share one
/// resolver, <c>FoldedConstOf</c>, on the read's seam. The controls: with no declaration the nearer constant folds, observably.
/// </summary>
public class N6ConstantFoldTests : IntegrationTestBase
{
    public N6ConstantFoldTests(ITestOutputHelper output) : base(output) { }

    private const string Divide = """
        try:
            print(7 / x)
        except ZeroDivisionError:
            print("ZeroDivisionError")
""";

    /// <summary>The divisor rule: at 16c454704 the nearer <c>const x = 2</c> told it the divisor is a nonzero
    /// constant, the zero guard was skipped, and <c>7 / x</c> over the module's <c>x = 0</c> printed <c>inf</c>.
    /// python 3.15.2 (with <c>const</c> spelled as a plain binding) raises ZeroDivisionError in every declared cell.</summary>
    [Theory]
    [InlineData("global in the reader",
        "x: int = 0\n\ndef outer() -> None:\n    const x: int = 2\n    def inner() -> None:\n        global x\n" + Divide + "\n    inner()\n\ndef main() -> None:\n    outer()\n",
        "ZeroDivisionError")]
    [InlineData("global in an intermediate function",
        "x: int = 0\n\ndef outer() -> None:\n    const x: int = 2\n    def middle() -> None:\n        global x\n        def inner() -> None:\n"
        + "            try:\n                print(7 / x)\n            except ZeroDivisionError:\n                print(\"ZeroDivisionError\")\n"
        + "        inner()\n    middle()\n\ndef main() -> None:\n    outer()\n",
        "ZeroDivisionError")]
    public void ADeclaredDivisor_IsNeverANearerConstant(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
        result.StandardOutput.Trim().Should().Be(expected, cell);
    }

    /// <summary>The implicit constant conversion: at 16c454704 the nearer <c>const x = 3</c> admitted <c>b: int8 = x</c>
    /// under <c>global x</c>, and C# refused the module's <c>int</c> (SPY0908 CS0266). The declared binding is an
    /// <c>int</c> variable, so the program is SPY0220, as with no nearer constant.</summary>
    [Fact]
    public void ADeclaredName_IsNotAnImplicitConstantConversion()
    {
        var result = CompileAndExecute(
            "x: int = 1000\n\ndef outer() -> None:\n    const x: int = 3\n    def inner() -> None:\n        global x\n        b: int8 = x\n        print(b)\n    inner()\n\ndef main() -> None:\n    outer()\n");
        result.Success.Should().BeFalse();
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", result.FailureSummary());
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0220", result.FailureSummary());
    }

    /// <summary>The control: with no declaration the nearer constant converts implicitly.</summary>
    [Fact]
    public void ANearerConstant_WithNoDeclaration_StillConvertsImplicitly()
    {
        var result = CompileAndExecute(
            "x: int = 1000\n\ndef outer() -> None:\n    const x: int = 3\n    def inner() -> None:\n        b: int8 = x\n        print(b)\n    inner()\n\ndef main() -> None:\n    outer()\n");
        result.Success.Should().BeTrue(result.FailureSummary());
        result.StandardOutput.Trim().Should().Be("3");
    }

    /// <summary>The divisor control that the fold decides: with no declaration the nearer constant folds, so <c>F</c> is a
    /// compile-time constant and may be a parameter default; were the fold to answer nothing, <c>= F</c> would be SPY0401
    /// (the fold-review of 8976bcd73: a <c>7 / x</c> control prints <c>3.5</c> either way, so it decided nothing).</summary>
    [Fact]
    public void ANearerConstant_WithNoDeclaration_StillFoldsTheDivisor()
    {
        var result = CompileAndExecute(
            "x: int = 0\n\ndef outer() -> None:\n    const x: int = 2\n    def inner() -> None:\n        const F: float = 7 / x\n"
            + "        def g(a: float = F) -> float:\n            return a\n        print(g())\n    inner()\n\ndef main() -> None:\n    outer()\n");
        result.Success.Should().BeTrue(result.FailureSummary());
        result.StandardOutput.Trim().Should().Be("3.5");
    }

    /// <summary>The other callers of the fold (the fold-review of 8976bcd73): a float constant's initializer (@ 16c454704
    /// <c>inf</c>; python ZeroDivisionError), the integer operand type and <c>max</c>'s resolver (@ 16c454704 SPY0908 CS1503;
    /// python <c>1001</c> / <c>1000</c>), and a tuple slice bound, which needs a constant (@ 16c454704 it took the nearer
    /// <c>3</c> and printed <c>(10, 20, 30)</c>; python slices by the module's <c>1000</c>, so a wrong value became SPY0320).</summary>
    [Theory]
    [InlineData("float constant initializer",
        "x: int = 0\n\ndef outer() -> None:\n    const x: int = 2\n    def inner() -> None:\n        global x\n        const F: float = 7 / x\n        print(F)\n"
        + "    try:\n        inner()\n    except ZeroDivisionError:\n        print(\"ZeroDivisionError\")\n\ndef main() -> None:\n    outer()\n",
        "ZeroDivisionError", null)]
    [InlineData("operand type and max",
        "x: int = 1000\n\ndef outer() -> None:\n    const x: int = 3\n    def inner() -> None:\n        global x\n        b: int8 = 1\n        print(b + x)\n        print(max(b, x))\n"
        + "    inner()\n\ndef main() -> None:\n    outer()\n",
        "1001\n1000", null)]
    [InlineData("tuple slice bound",
        "x: int = 1000\n\ndef outer() -> None:\n    const x: int = 3\n    def inner() -> None:\n        global x\n        t = (10, 20, 30, 40, 50)\n        print(t[0:x])\n"
        + "    inner()\n\ndef main() -> None:\n    outer()\n",
        null, "SPY0320")]
    public void EveryFoldCaller_ReadsTheDeclaredBinding(string cell, string source, string? expected, string? refusal)
    {
        var result = CompileAndExecute(source);
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", $"{cell}: {result.FailureSummary()}");
        if (refusal != null)
        {
            result.Success.Should().BeFalse(cell);
            result.RawDiagnostics.Should().Contain(d => d.Code == refusal, $"{cell}: {result.FailureSummary()}");
            return;
        }
        result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
        result.StandardOutput.Trim().Replace("\r\n", "\n").Should().Be(expected, cell);
    }
}
