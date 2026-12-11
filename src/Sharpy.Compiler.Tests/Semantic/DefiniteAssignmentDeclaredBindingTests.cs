using FluentAssertions;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Semantic.Validation;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Tests.Infrastructure;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-4f7aad T4 (D2; #2424 c2, c3): definite assignment reads the declared binding, and every function-like body is its host.
/// <list type="bullet">
/// <item>Under a nested def's <c>global x</c> / <c>nonlocal x</c>, a read or store of <c>x</c> concerns the declared binding (D1's record), never
/// the holder's same-spelled bare local: a declared read over an unassigned nearer local runs (c3), and a declared store does not assign that
/// local, so a sibling's undeclared read of it is still N5's refusal (c2). A <c>nonlocal</c> that names the holder's local is the local's.</item>
/// <item>An accessor body — a property getter or setter (instance or module), an event accessor, a property observer — is analyzed as a
/// function's is: an unassigned read there was CS0165 behind SPY0908 (an ICE) and is SPY0600; a correct accessor program still runs.</item>
/// </list>
/// Python twins measured with CPython 3.15.2 (each cell's comment).
/// </summary>
public class DefiniteAssignmentDeclaredBindingTests : IntegrationTestBase
{
    public DefiniteAssignmentDeclaredBindingTests(ITestOutputHelper output) : base(output) { }

    private static readonly FeatureFlags Observers = FeatureFlags.None.Enable("property_observers");

    /// <summary>Programs that run under the declared binding, with python's output.</summary>
    public static IEnumerable<object[]> DeclaredRuns => new[]
    {
        // #2424 c3: python `1` (before: SPY0600 on the declared read).
        new object[] { "c3-global-read-over-unassigned-nearer",
            "x: int = 1\n\ndef main() -> None:\n    x: int\n    def read() -> None:\n        global x\n        print(x)\n    read()\n", "1" },
        // The declaration two defs down: python `1`.
        new object[] { "global-read-two-defs-down",
            "x: int = 1\n\ndef main() -> None:\n    x: int\n    def g() -> None:\n        def h() -> None:\n            global x\n            print(x)\n        h()\n    g()\n",
            "1" },
        // Positive control of the nonlocal arm: the declaration names the holder's local, so its store assigns it. python `2`.
        new object[] { "nonlocal-store-assigns-the-holders-local",
            "def main() -> None:\n    x: int\n    def change() -> None:\n        nonlocal x\n        x = 2\n    def read() -> None:\n        print(x)\n    change()\n    read()\n",
            "2" },
        // In an accessor body: python `5` `1`.
        new object[] { "accessor-global-read-over-unassigned-nearer",
            "x: int = 5\n\nclass H:\n    property get r(self) -> int:\n        x: int\n        def g() -> None:\n            global x\n            print(x)\n        g()\n        return 1\n\ndef main() -> None:\n    print(H().r)\n",
            "5\n1" },
    };

    [Theory]
    [MemberData(nameof(DeclaredRuns))]
    public void DeclaredBinding_Runs_WithPythonsValue(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeTrue($"{cell}: {result.FailureSummary()}");
        result.StandardOutput.Trim().ReplaceLineEndings("\n").Should().Be(expected, cell);
    }

    /// <summary>Programs whose read is the holder's unassigned local: N5's refusal (SPY0600), python's NameError.</summary>
    public static IEnumerable<object[]> UnassignedNearerRefused => new[]
    {
        // #2424 c2: python NameError (before: `0`, the CLR default, since the declared store counted as assigning the holder's local).
        new object[] { "c2-sibling-read-past-a-declared-store",
            "x: int = 1\n\ndef main() -> None:\n    x: int\n    def change() -> None:\n        global x\n        x = 2\n    def read() -> None:\n        print(x)\n    change()\n    read()\n" },
        // The sibling of an accessor's declaring def: python NameError (before: CS0165, an ICE).
        new object[] { "accessor-sibling-read-past-a-declared-store",
            "x: int = 5\n\nproperty get m() -> int:\n    x: int\n    def change() -> None:\n        global x\n        x = 2\n    def read() -> None:\n        print(x)\n    change()\n    read()\n    return 1\n\ndef main() -> None:\n    print(m)\n" },
        // An undeclared read in an accessor's nested def: python NameError (before: CS0165, an ICE).
        new object[] { "accessor-undeclared-nested-read",
            "x: int = 5\n\nclass H:\n    property get r(self) -> int:\n        x: int\n        def g() -> None:\n            print(x)\n        g()\n        return 1\n\ndef main() -> None:\n    print(H().r)\n" },
    };

    [Theory]
    [MemberData(nameof(UnassignedNearerRefused))]
    public void UnassignedNearer_IsRefused_Spy0600(string cell, string source)
    {
        var result = CompileAndExecute(source);
        result.Success.Should().BeFalse(cell);
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0600", $"{cell}: {result.FailureSummary()}");
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", cell);
    }

    /// <summary>Every accessor host, each with an unassigned read (refused, SPY0600; python UnboundLocalError) and a twin that assigns it on every
    /// path (runs). The refusal's twin is the positive control: the same body, analyzed, compiles.</summary>
    public static IEnumerable<object[]> AccessorHosts => new[]
    {
        new object[] { "instance-getter",
            "class H:\n    q0: int = 0\n    property get r(self) -> int:\n        x: int\n{0}        return x\n\ndef main() -> None:\n    print(H().r)\n",
            "        if self.q0 == 0:\n            x = 1\n        else:\n            x = 2\n", "1", false },
        new object[] { "instance-setter",
            "class H:\n    q0: int = 0\n    property get r(self) -> int:\n        return self.q0\n    property set r(self, v0: int):\n        x: int\n{0}        self.q0 = x\n\ndef main() -> None:\n    h: H = H()\n    h.r = 4\n    print(h.r)\n",
            "        if v0 > 0:\n            x = v0 + 1\n        else:\n            x = 0\n", "5", false },
        new object[] { "module-accessor",
            "property get m() -> int:\n    x: int\n{0}    return x\n\ndef main() -> None:\n    print(m)\n",
            "    x = 41\n", "41", false },
        new object[] { "event-accessor",
            "from system import Action\n\nclass Pub:\n    _handlers: list[Action[int]] = []\n\n    event add changed(self, handler: Action[int]):\n        n: int\n{0}        print(n)\n        self._handlers.append(handler)\n\n    event remove changed(self, handler: Action[int]):\n        self._handlers.remove(handler)\n\ndef on(v: int) -> None:\n    print(v)\n\ndef main() -> None:\n    p = Pub()\n    p.changed += on\n",
            "        n = 3\n", "3", false },
        new object[] { "property-observer",
            "class W:\n    property count: int = 1\n        after_set(old_value):\n            n: int\n{0}            print(n)\n\ndef main() -> None:\n    w = W()\n    w.count = 5\n",
            "            if old_value > 0:\n                n = old_value\n            else:\n                n = 0\n", "1", true },
    };

    [Theory]
    [MemberData(nameof(AccessorHosts))]
    public void AccessorBody_UnassignedRead_IsSpy0600(string host, string template, string assign, string runs, bool observers)
    {
        _ = assign;
        _ = runs;
        var result = CompileAndExecute(template.Replace("{0}", ""), features: observers ? Observers : null);
        result.Success.Should().BeFalse(host);
        result.RawDiagnostics.Should().Contain(d => d.Code == "SPY0600", $"{host}: {result.FailureSummary()}");
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", host);
    }

    [Theory]
    [MemberData(nameof(AccessorHosts))]
    public void AccessorBody_AssignedOnEveryPath_Runs(string host, string template, string assign, string runs, bool observers)
    {
        var result = CompileAndExecute(template.Replace("{0}", assign), features: observers ? Observers : null);
        result.Success.Should().BeTrue($"{host}: {result.FailureSummary()}");
        result.StandardOutput.Trim().Should().Be(runs, host);
    }
}

/// <summary>
/// plan-4f7aad T4: the runtime-checked read record (#1839) reads the declared binding too. A nested def's read of a FLAGGED local (one a
/// suppression-capable <c>with</c> can leave unset) is recorded runtime-checked; under the def's own <c>global</c> the read is the module
/// binding's, never the flagged local's, so it is not recorded (the control: the same read with no declaration is).
/// </summary>
public class DefiniteAssignmentDeclaredFlaggedReadTests
{
    private const string Program = @"
class Sup:
    def __enter__(self) -> int:
        return 1
    def __exit__(self, t: object?, v: Exception?, b: object?) -> bool:
        return True

def maybe_raise(flag: bool) -> None:
    if flag:
        raise ValueError(""boom"")

n: int = 7

def main() -> None:
    n: int
    with Sup():
        maybe_raise(True)
        n = 5
    def g() -> None:
{0}        print(n)
    g()
";

    [Theory]
    [InlineData("        global n\n", false)]
    [InlineData("", true)]
    public void NestedDefRead_OfAFlaggedLocal_IsRuntimeCheckedOnlyWhenUndeclared(string declaration, bool recorded)
    {
        var (module, info) = Analyze(Program.Replace("{0}", declaration));
        var g = AstDescendants.SelfAndDescendants(module).OfType<FunctionDef>().Single(f => f.Name == "g");
        var read = AstDescendants.SelfAndDescendants(g).OfType<Identifier>().Single(i => i.Name == "n");
        info.IsRuntimeCheckedRead(read).Should().Be(recorded, declaration.Length > 0 ? "the declared read is the module binding's" : "the control");
    }

    private static (Module Module, SemanticInfo Info) Analyze(string source)
    {
        var lexer = new Sharpy.Compiler.Lexer.Lexer(source, NullLogger.Instance);
        var parser = new Sharpy.Compiler.Parser.Parser(lexer.TokenizeAll(), NullLogger.Instance);
        var module = parser.ParseModule();

        var symbolTable = new SymbolTable(new BuiltinRegistry());
        var semanticInfo = new SemanticInfo();
        var semanticBinding = new SemanticBinding();
        var nameResolver = new NameResolver(symbolTable, NullLogger.Instance, semanticBinding);
        nameResolver.ResolveDeclarations(module);
        nameResolver.ResolveInheritance();
        semanticBinding.MaterializeInheritance();

        var typeResolver = new TypeResolver(symbolTable, semanticInfo, NullLogger.Instance);
        var pipeline = ValidationPipelineFactory.CreateDefault(NullLogger.Instance);
        var typeChecker = new TypeChecker(symbolTable, semanticInfo, typeResolver, NullLogger.Instance, pipeline)
        {
            SemanticBinding = semanticBinding
        };
        typeChecker.CheckModule(module);
        typeChecker.Diagnostics.GetErrors().Should().BeEmpty("the probe program compiles");
        return (module, semanticInfo);
    }
}
