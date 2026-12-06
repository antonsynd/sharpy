using FluentAssertions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-4f7aad T9: a refused <c>global</c> / <c>nonlocal</c> declaration is the one diagnostic. A name whose declaration was refused
/// for naming no binding (R-SZ's later binding, no module binding, a contradicted keyword) answers every consumer "refused, stop":
/// the read, the callee, lambda-body pre-inference (callee and operand) and the lambda binding's inferability check, the store forms
/// and definite assignment — none resolves the spelling past the declaration to report what the walk's binding could not type. Over
/// the module's own def, class or struct (#2424 comment 7430743614) the declaration is SPY0623 and keeps its target, so a read or a
/// call under it reports nothing further. Measured @ 9b9abffff (before): the R-SZ lambda cells cascaded SPY0343 (the sweep's four
/// BoundAfter rows), the no-binding lambdas SPY0343, and a refused <c>nonlocal x</c> over a module <c>x: int</c> SPY0230 ("'x' is
/// not callable") from the walk's module binding; the module-def cell ran.
/// </summary>
public class N6RefusedDeclarationCascadeTests : IntegrationTestBase
{
    public N6RefusedDeclarationCascadeTests(ITestOutputHelper output) : base(output) { }

    public static TheoryData<string, string> Cells => new()
    {
        { "BoundAfterLambdaOperand", "def f() -> None:\n    def g() -> None:\n        nonlocal x\n        lam = lambda p: p + x\n        print(lam(1))\n    x: int = 13\n    g()\n    print(x)\ndef main() -> None:\n    f()\n" },
        { "BoundAfterLambdaCall", "def f() -> None:\n    def g() -> None:\n        nonlocal x\n        lam = lambda p: x(p)\n        print(lam(1))\n    def x(v: int) -> int:\n        return v + 1\n    g()\n    print(x(1))\ndef main() -> None:\n    f()\n" },
        { "NoBindingEveryConsumer", "def g() -> None:\n    global nope\n    lam = lambda p: nope(p)\n    print(lam(1))\n    lam2 = lambda q: q + nope\n    print(nope(2))\n    print(nope.attr)\n    print(nope[0])\n    for y in nope:\n        print(y)\n    z: int = nope\n    w = nope + 1\n    print(len(nope))\ndef main() -> None:\n    g()\n" },
        { "BoundAfterOverModuleValue", "x: int = 4\ndef f() -> None:\n    def g() -> None:\n        nonlocal x\n        lam = lambda p: x(p)\n        print(lam(1))\n        lam2 = lambda q: q + x\n        print(x(2))\n        w = x + 1\n    def x(v: int) -> int:\n        return v + 1\n    g()\ndef main() -> None:\n    f()\n" },
        { "BoundAfterStoreForms", "x: int = 4\ndef set_it(r: out int) -> None:\n    r = 5\ndef f() -> None:\n    def g() -> None:\n        nonlocal x\n        x = 3\n        x += 1\n        print((x := 7))\n        set_it(out x)\n        y = x * 2\n        print(y)\n        z: list[int] = [x]\n        print(z)\n        lam = lambda p: x(p)\n    x: int = 13\n    g()\ndef main() -> None:\n    f()\n" },
        { "NoBindingStoreForms", "def g() -> None:\n    global nope\n    nope = 3\n    nope += 1\n    print((nope := 7))\n    if nope is not None:\n        print(nope)\n    q = [nope for _ in range(2)]\n    print(q)\ndef main() -> None:\n    g()\n" },
        { "GlobalOverModuleDef", "def x(v: int) -> int:\n    return v + 1\ndef g() -> None:\n    global x\n    lam = lambda p: x(p)\n    print(lam(1))\n    h = x\n    print(h(2))\n    print(x(3))\ndef main() -> None:\n    g()\n" },
        { "ContradictedKeyword", "x: int = 4\ndef main() -> None:\n    x: int = 1\n    def g() -> None:\n        nonlocal x\n        global x\n        lam = lambda p: p + x\n        print(lam(1))\n        print(x(2))\n    g()\n" },
    };

    [Theory]
    [MemberData(nameof(Cells))]
    public void RefusedDeclaration_IsTheOneDiagnostic(string cell, string source)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeFalse(cell);
        result.RawDiagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Error).Select(d => d.Code).Distinct()
            .Should().Equal(new[] { "SPY0623" }, $"{cell}: {result.FailureSummary()}");
    }
}
