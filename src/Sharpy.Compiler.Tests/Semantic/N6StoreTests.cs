using System;
using System.IO;
using System.Linq;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Infrastructure;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// N6's store half (plan-074752 D3, D8; R-KD, R-QS, Q2, O2; #2424): a bare store binds its own
/// function, and crosses a function boundary only under the function's <c>global</c> /
/// <c>nonlocal</c>. Every form reaches the one seam: <c>=</c>, an augmented operator, <c>??=</c>, a
/// walrus, a tuple leaf, a star head, and an <c>out x</c> / <c>ref x</c> argument. Undeclared, a
/// crossing store is SPY0621 with the declaration as its steer; declared, it writes the declared
/// binding. A comprehension is no function (R-QS); a lambda is one and cannot declare. An inline
/// <c>out x: T</c> never crosses (D8): over an outer name it is a fresh local, as <c>out let x</c> is.
/// </summary>
public class N6StoreTests : IntegrationTestBase
{
    public N6StoreTests(ITestOutputHelper output) : base(output)
    {
    }

    private const string Helpers = """

        def parse(s: str, r: out int) -> bool:
            r = 4
            return True

        def bump(r: ref int) -> None:
            r += 1

        def main() -> None:
            pass
        """;

    public static TheoryData<string, string, string, string> RefusalCells => new()
    {
        { "Plain", "x: int = 5\ndef f() -> None:\n    x = 15\n" + Helpers, "SPY0621", "declare 'global x'" },
        { "Augmented", "x: int = 5\ndef f() -> None:\n    x += 1\n" + Helpers, "SPY0621", "The augmented store to 'x'" },
        { "Walrus", "x: int = 5\ndef f() -> None:\n    if (x := 3) > 0:\n        pass\n" + Helpers, "SPY0621", "The ':=' store to 'x'" },
        { "TupleLeaf", "x: int = 5\ndef f() -> None:\n    a, x = 1, 2\n    print(a)\n" + Helpers, "SPY0621", "The unpacking store to 'x'" },
        { "StarHead", "x: int = 5\ndef f() -> None:\n    x, *rest = [1, 2, 3]\n    print(rest)\n" + Helpers, "SPY0621", "The unpacking store to 'x'" },
        { "CoalesceAssign", "x: int | None = None\ndef f() -> None:\n    x ??= 4\n" + Helpers, "SPY0621", "The '??=' store to 'x'" },
        { "OutArgument", "x: int = 5\ndef f() -> None:\n    parse(\"1\", out x)\n" + Helpers, "SPY0621", "The 'out x' argument" },
        { "RefArgument", "x: int = 5\ndef f() -> None:\n    bump(ref x)\n" + Helpers, "SPY0621", "The 'ref x' argument" },
        { "ModuleProperty", "property p: int = 0\ndef f() -> None:\n    p = 3\n" + Helpers, "SPY0621", "the module's property 'p'" },
        { "EnclosingFunction", "def f() -> None:\n    z: int = 1\n    def g() -> None:\n        z = 2\n    g()\n" + Helpers, "SPY0621", "declare 'nonlocal z'" },
        { "EnclosingParameter", "def f(n: int) -> None:\n    def g() -> None:\n        n += 1\n    g()\n" + Helpers, "SPY0621", "the enclosing function's parameter 'n'" },
        { "ComprehensionIsTheFunctions", "x: int = 5\ndef f() -> list[int]:\n    return [(x := v) for v in [1]]\n" + Helpers, "SPY0621", "declare 'global x'" },
        { "LambdaWalrus", "x: int = 5\ndef f() -> None:\n    g = lambda: (x := 4)\n" + Helpers, "SPY0621", "a lambda cannot declare it" },
        { "LambdaWalrusOverEnclosing", "def f() -> None:\n    z: int = 1\n    g = lambda: (z := 4)\n" + Helpers, "SPY0621", "a lambda cannot declare it" },
        { "MethodOverModuleVariable", "x: int = 5\nclass C:\n    def m(self) -> None:\n        x = 15\n" + Helpers, "SPY0621", "declare 'global x'" },
        { "EnclosingLet", "def f() -> None:\n    let z = 1\n    def g() -> None:\n        z = 2\n    g()\n" + Helpers, "SPY0225", "'let' binding" },
        { "ModuleConst", "const K: int = 3\ndef f() -> None:\n    K = 4\n" + Helpers, "SPY0225", "constant" },
        { "ModuleConstOutArgument", "const K: int = 3\ndef f() -> None:\n    parse(\"1\", out K)\n" + Helpers, "SPY0389", "is a const" },
        { "ModulePropertyRefArgument", "property p: int = 0\ndef f() -> None:\n    bump(ref p)\n" + Helpers, "SPY0389", "is a property" },
        { "ClassAttributeStaysR_Y", "class C:\n    count: int = 0\n    def m(self) -> None:\n        count = 1\n" + Helpers, "SPY0606", "class attribute" },
    };

    [Theory]
    [MemberData(nameof(RefusalCells))]
    public void UndeclaredCrossingStore_Refuses(string cell, string source, string code, string fragment)
    {
        var result = CompileAndExecute(source);

        Assert.False(result.Success, cell + " compiled; output: " + result.StandardOutput);
        var all = string.Join(" | ", result.RawDiagnostics.Select(d => d.Code + " " + d.Message));
        Assert.True(
            result.RawDiagnostics.Any(d => d.IsError && d.Code == code && d.Message.Contains(fragment)),
            cell + ": expected " + code + " containing '" + fragment + "'; got " + all);
        Assert.True(result.RawDiagnostics.Count(d => d.IsError) == 1, cell + ": one store, one diagnostic; got " + all);
    }

    public static TheoryData<string, string, string> RunCells => new()
    {
        {
            "SameFunctionUnchanged",
            """
            x: int = 5

            def f() -> None:
                x: int = 1
                x += 1
                a, x = 0, x + 1
                print(x)

            def main() -> None:
                f()
                print(x)
            """,
            "3\n5\n"
        },
        {
            // Every form under `global x` writes the module's variable.
            "DeclaredEveryForm",
            """
            x: int = 5
            n: int | None = None

            def parse(s: str, r: out int) -> bool:
                r = 4
                return True

            def bump(r: ref int) -> None:
                r += 1

            def f() -> None:
                global x, n
                x += 1
                print(x)
                parse("1", out x)
                print(x)
                bump(ref x)
                print(x)
                a, x = 7, 8
                print(a)
                x, *rest = [9, 10]
                print(rest)
                n ??= 3
                if (x := x + 1) > 0:
                    pass

            def main() -> None:
                f()
                print(x)
                print(n)
            """,
            "6\n4\n5\n7\n[10]\n10\n3\n"
        },
        {
            "NonlocalEveryForm",
            """
            def outer() -> None:
                z: int = 1
                def inner() -> None:
                    nonlocal z
                    z += 10
                    q, z = 0, z + 1
                    print(q)
                inner()
                print(z)

            def main() -> None:
                outer()
            """,
            "0\n12\n"
        },
        {
            // R-QS: a comprehension is its function's; at module level its walrus writes the module's variable.
            "ModuleComprehensionWalrus",
            """
            w: int = 0
            ws: list[int] = [(w := v) for v in [9]]

            def main() -> None:
                print(w)
                print(ws)
            """,
            "9\n[9]\n"
        },
        {
            // R-QS: in a function, a comprehension's walrus writes the function's own local.
            "FunctionComprehensionWalrus",
            """
            def f() -> None:
                z: int = 15
                ws: list[int] = [(z := v) for v in [2]]
                print(z)
                print(ws)

            def main() -> None:
                f()
            """,
            "2\n[2]\n"
        },
        {
            // D8 (O2): an inline `out x: T` over a module variable is a fresh local, as `out let x` is.
            "InlineOutOverModuleVariable",
            """
            x: int = 15

            def parse(s: str, r: out int) -> bool:
                r = 1
                return True

            def f() -> None:
                parse("1", out x: int)
                print(x)

            def main() -> None:
                f()
                print(x)
            """,
            "1\n15\n"
        },
        {
            "InlineOutAutoOverEnclosingVariable",
            """
            def parse(s: str, r: out int) -> bool:
                r = 1
                return True

            def f() -> None:
                x: int = 15
                def g() -> None:
                    parse("1", out x: auto)
                    print(x)
                g()
                print(x)

            def main() -> None:
                f()
            """,
            "1\n15\n"
        },
        {
            // D8: no const check reaches an inline declaration over an outer name.
            "InlineOutOverModuleConst",
            """
            const x: int = 15

            def parse(s: str, r: out int) -> bool:
                r = 1
                return True

            def f() -> None:
                parse("1", out x: int)
                print(x)

            def main() -> None:
                f()
                print(x)
            """,
            "1\n15\n"
        },
        {
            // A read crosses freely: N6 is a store rule.
            "ReadOfModuleVariableRuns",
            """
            x: int = 5

            def f() -> int:
                return x + 1

            def main() -> None:
                print(f())
            """,
            "6\n"
        },
    };

    [Theory]
    [MemberData(nameof(RunCells))]
    public void Store_Runs(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);

        Assert.True(result.Success, cell + ": " + string.Join(" | ", result.CompilationErrors));
        Assert.Equal(expected, result.StandardOutput);
    }

    [Fact]
    public void StoreUnderARefusedDeclaration_IsNotReportedAgain()
    {
        var result = CompileAndExecute("""
            const K: int = 3

            def f() -> None:
                global K
                K = 4
                K += 1

            def main() -> None:
                f()
            """);

        var errors = result.RawDiagnostics.Where(d => d.IsError).ToList();
        Assert.True(errors.Count == 1 && errors[0].Code == "SPY0225",
            string.Join(" | ", errors.Select(d => d.Code + " " + d.Message)));
    }

    /// <summary>
    /// Q3: `global counter` names the binding an import made, and the declared store writes it; the
    /// undeclared store is SPY0621 naming the imported variable. Checked through the project route. The
    /// declared program's run is T6's (D5 spells the import's store target, `LibModule.Counter__set`), so
    /// this cell asserts the checker's verdict only.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoreOverAnImportedVariable(bool declared)
    {
        var projectDir = Path.Combine(Path.GetTempPath(), $"sharpy_n6_import_{Guid.NewGuid():N}");
        Directory.CreateDirectory(projectDir);
        try
        {
            File.WriteAllText(Path.Combine(projectDir, "lib.spy"),
                "counter: int = 0\n\ndef show() -> None:\n    print(counter)\n");
            File.WriteAllText(Path.Combine(projectDir, "main.spy"),
                "from lib import counter, show\n\ndef bump() -> None:\n"
                + (declared ? "    global counter\n" : "")
                + "    counter += 5\n\ndef main() -> None:\n    bump()\n    show()\n");

            var result = CompileAndExecuteProject(projectDir, "main.spy");
            var all = string.Join(" | ", result.RawDiagnostics.Select(d => d.Code + " " + d.Message));

            if (declared)
            {
                Assert.DoesNotContain(result.RawDiagnostics,
                    d => d.Code is "SPY0621" or "SPY0622" or "SPY0623" or "SPY0225" or "SPY0200");
            }
            else
            {
                Assert.True(result.RawDiagnostics.Any(d => d.Code == "SPY0621" && d.Message.Contains("imported variable 'counter'")), all);
            }
        }
        finally
        {
            try
            { Directory.Delete(projectDir, recursive: true); }
            catch (IOException)
            { }
        }
    }

    [Fact]
    public void DeclaredStore_RecordsTheBindingItWrites()
    {
        var a = LocalBindingTestHarness.Analyze("""
            x: int = 5

            def f() -> None:
                global x
                x = 15

            def g() -> None:
                y: int = 1
                y = 2

            def main() -> None:
                f()
                g()
            """);

        var moduleX = a.Info.GetDeclarationSymbol(
            AstDescendants.SelfAndDescendants(a.Module).OfType<VariableDeclaration>().Single(d => d.Name == "x"));
        var declared = a.Info.GetTargetBinding(a.AssignmentTarget("x", 0));
        Assert.NotNull(moduleX);
        Assert.Equal(TargetBindingKind.Rebinds, declared?.Kind);
        Assert.Same(moduleX, declared?.Writes);

        var local = a.Info.GetTargetBinding(a.AssignmentTarget("y", 0));
        Assert.Equal(TargetBindingKind.Rebinds, local?.Kind);
        Assert.Null(local?.Writes);
    }
}
