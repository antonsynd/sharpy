using System.Linq;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// N6's declaration half (P79 D2, R-RK; #2424): before a function body is checked, its own statements
/// (blocks in, nested defs and lambdas out) give each declared name ONE status, <c>Global</c> or
/// <c>Nonlocal</c>, with the binding it names. A declaration names a binding and never creates one
/// (R-RK); every use of the name in that function asks the one map, so a nearer binding never answers.
/// The run cells are python's programs with python's output (CPython 3.15.2); the refusal cells are
/// the SPY0623 / SPY0225 shapes of D2, each with a running twin among the run cells.
/// </summary>
public class N6DeclarationTests : IntegrationTestBase
{
    public N6DeclarationTests(ITestOutputHelper output) : base(output)
    {
    }

    public static TheoryData<string, string, string> RunCells => new()
    {
        {
            "GlobalFromFunction",
            """
            x: int = 5

            def f() -> None:
                global x
                x = 15
                print(x)

            def main() -> None:
                f()
                print(x)
            """,
            "15\n15\n"
        },
        {
            "NonlocalCounter",
            """
            def make() -> int:
                count: int = 0
                def inc() -> None:
                    nonlocal count
                    count += 1
                inc()
                inc()
                inc()
                return count

            def main() -> None:
                print(make())
            """,
            "3\n"
        },
        {
            // A declared name's read asks the declaration, never the nearer binding: python prints 5.
            "NearerFunctionBinds",
            """
            x: int = 5

            def f() -> None:
                x: int = 13
                def g() -> None:
                    global x
                    print(x)
                    x = 15
                    print(x)
                g()
                print(x)

            def main() -> None:
                f()
                print(x)
            """,
            "5\n15\n13\n15\n"
        },
        {
            // 'nonlocal' passes a function that does not bind the name.
            "NearerFunctionPasses",
            """
            def a() -> None:
                y: int = 13
                def b() -> None:
                    def c() -> None:
                        nonlocal y
                        y += 1
                        print(y)
                    c()
                    print(y)
                b()
                print(y)

            def main() -> None:
                a()
            """,
            "14\n14\n14\n"
        },
        {
            "GlobalInBlock",
            """
            x: int = 1

            def f(flag: bool) -> None:
                if flag:
                    global x
                x = 2

            def main() -> None:
                f(False)
                print(x)
            """,
            "2\n"
        },
        {
            // O1's control: an undeclared comprehension target is the comprehension's own name.
            "UndeclaredComprehensionTarget",
            """
            x: int = 7

            def f() -> list[int]:
                return [x * 2 for x in [1, 2]]

            def main() -> None:
                print(f())
                print(x)
            """,
            "[2, 4]\n7\n"
        },
        {
            // O1's control inside a declaring function: a comprehension target the function does not declare
            // stays the comprehension's own name.
            "UndeclaredComprehensionTargetBesideADeclaration",
            """
            x: int = 7
            total: int = 0

            def f() -> list[int]:
                global total
                total = 1
                return [x * 2 for x in [1, 2]]

            def main() -> None:
                print(f())
                print(x)
                print(total)
            """,
            "[2, 4]\n7\n1\n"
        },
        {
            // A comprehension's read of a declared name is not a use before the declaration.
            "DeclaredNameReadInComprehension",
            """
            x: int = 3

            def f() -> list[int]:
                global x
                x = 4
                return [x + i for i in [0, 1]]

            def main() -> None:
                print(f())
            """,
            "[4, 5]\n"
        },
        {
            // A read in a comprehension's element, a later 'for' or an 'if' is the comprehension's own scope,
            // so it is not a use before the declaration (CPython 3.15.2 prints the same).
            "DeclaredNameReadInComprehensionBeforeTheDeclaration",
            """
            x: list[int] = [3]

            def f() -> None:
                print([x[0] + i for j in [0] for i in x if x[0] > 0])
                global x
                x = [4]

            def main() -> None:
                f()
                print(x)
            """,
            "[6]\n[4]\n"
        },
    };

    [Theory]
    [MemberData(nameof(RunCells))]
    public void Declaration_Runs(string cell, string source, string expected)
    {
        var result = CompileAndExecute(source);

        Assert.True(result.Success, cell + ": " + string.Join(" | ", result.CompilationErrors));
        Assert.Equal(expected, result.StandardOutput);
    }

    /// <summary>
    /// The declared store from a method body: the checker accepts it and records the module variable,
    /// and the emitter's store target names it through the module's members class from the type body
    /// (D5, #2151).
    /// </summary>
    [Fact]
    public void GlobalFromMethod_Runs()
    {
        var result = CompileAndExecute("""
            total: int = 0

            class Acc:
                def add(self, n: int) -> None:
                    global total
                    total += n

            def main() -> None:
                a = Acc()
                a.add(4)
                a.add(5)
                print(total)
            """);

        Assert.True(result.Success, string.Join(" | ", result.CompilationErrors));
        Assert.Equal("9\n", result.StandardOutput);
    }

    [Fact]
    public void GlobalFromMethod_Checks()
    {
        var result = CompileAndExecute("""
            total: int = 0

            class Acc:
                def add(self, n: int) -> None:
                    global total
                    total += n

            def main() -> None:
                Acc().add(4)
            """);

        Assert.DoesNotContain(result.RawDiagnostics, d => d.Code is "SPY0621" or "SPY0622" or "SPY0623" or "SPY0225");
    }

    public static TheoryData<string, string, string, string> RefusalCells => new()
    {
        // R-RK: 'global' names a binding and never creates one (python accepts all four and prints 15 15).
        { "RRK_Function", """
            def f() -> None:
                global y
                y = 15
                print(y)

            def main() -> None:
                f()
            """, "SPY0623", "names no module binding" },
        { "RRK_Method", """
            class C:
                def m(self) -> None:
                    global y
                    y = 15
                    print(y)

            def main() -> None:
                C().m()
            """, "SPY0623", "names no module binding" },
        { "RRK_NestedFunction", """
            def f() -> None:
                def g() -> None:
                    global y
                    y = 15
                    print(y)
                g()

            def main() -> None:
                f()
            """, "SPY0623", "names no module binding" },
        { "RRK_PropertyBody", """
            class C:
                property get v(self) -> int:
                    global y
                    y = 15
                    return y

            def main() -> None:
                print(C().v)
            """, "SPY0623", "names no module binding" },

        // R-KX: a same-function 'let x' / 'x: T' after the declaration.
        { "LetAfterGlobal", """
            x: int = 1

            def f() -> None:
                global x
                let x = 3

            def main() -> None:
                f()
            """, "SPY0623", "(R-KX)" },
        { "AnnotatedAfterGlobal", """
            x: int = 1

            def f() -> None:
                global x
                x: int = 3

            def main() -> None:
                f()
            """, "SPY0623", "(R-KX)" },

        // Q4, O1: the declared name as the target of a binder site.
        { "ForTarget", """
            x: int = 1

            def f() -> None:
                global x
                for x in [1, 2]:
                    pass

            def main() -> None:
                f()
            """, "SPY0623", "for t in" },
        { "ExceptTarget", """
            e: Exception | None = None

            def f() -> None:
                global e
                try:
                    raise ValueError("v")
                except ValueError as e:
                    pass

            def main() -> None:
                f()
            """, "SPY0623", "(R-MI)" },
        { "MatchCapture", """
            x: int = 1

            def f(v: int) -> None:
                global x
                match v:
                    case x:
                        pass

            def main() -> None:
                f(2)
            """, "SPY0623", "(R-MI)" },
        { "ComprehensionTarget", """
            x: int = 1

            def f() -> list[int]:
                global x
                return [x for x in [1, 2]]

            def main() -> None:
                print(f())
            """, "SPY0623", "(R-MI)" },
        { "NestedDef", """
            x: int = 1

            def f() -> None:
                global x
                def x() -> int:
                    return 2

            def main() -> None:
                f()
            """, "SPY0623", "cannot bind it again" },
        { "InlineOut", """
            x: int = 1

            def parse(s: str, result: out int) -> bool:
                result = 4
                return True

            def f() -> None:
                global x
                parse("4", out x: int)

            def main() -> None:
                f()
            """, "SPY0623", "(R-MI)" },
        { "LocalConst", """
            x: int = 1

            def f() -> None:
                global x
                const x: int = 2

            def main() -> None:
                f()
            """, "SPY0623", "cannot bind it again" },

        // Position: a type body or the module.
        { "ClassBody", """
            x: int = 1

            class H:
                global x
                v: int = 2

            def main() -> None:
                print(H().v)
            """, "SPY0623", "in a type body" },
        { "StructBody", """
            x: int = 1

            struct S:
                global x
                v: int

            def main() -> None:
                pass
            """, "SPY0623", "in a type body" },
        { "ModuleLevelGlobal", """
            x: int = 1
            global x

            def main() -> None:
                print(x)
            """, "SPY0623", "at module level" },
        { "ModuleLevelNonlocal", """
            x: int = 1
            nonlocal x

            def main() -> None:
                print(x)
            """, "SPY0623", "at module level" },

        // A use before the declaration.
        { "ReadBeforeGlobal", """
            x: int = 1

            def f() -> None:
                print(x)
                global x
                x = 2

            def main() -> None:
                f()
            """, "SPY0623", "used prior to global declaration" },
        // A comprehension's outermost iterator runs in the enclosing scope (python: "used prior to global declaration").
        { "ReadBeforeGlobalInListComprehensionOutermostIterator", """
            x: list[int] = [1]

            def f() -> None:
                print([i for i in x])
                global x
                x = [2]

            def main() -> None:
                f()
            """, "SPY0623", "used prior to global declaration" },
        // A comprehension's outermost iterator runs in the enclosing scope (python: "used prior to global declaration").
        { "ReadBeforeGlobalInDictComprehensionOutermostIterator", """
            x: list[int] = [1]

            def f() -> None:
                print({i: 1 for i in x})
                global x
                x = [2]

            def main() -> None:
                f()
            """, "SPY0623", "used prior to global declaration" },
        // A comprehension's outermost iterator runs in the enclosing scope (python: "used prior to global declaration").
        { "ReadBeforeGlobalInGeneratorExpressionOutermostIterator", """
            x: list[int] = [1]

            def f() -> None:
                print(list(i for i in x))
                global x
                x = [2]

            def main() -> None:
                f()
            """, "SPY0623", "used prior to global declaration" },
        { "StoreBeforeGlobal", """
            x: int = 1

            def f() -> None:
                x = 3
                global x

            def main() -> None:
                f()
            """, "SPY0623", "used prior to global declaration" },

        // 'nonlocal' without a function binding.
        { "NonlocalNoBinding", """
            def f() -> None:
                def g() -> None:
                    nonlocal z
                    z = 2
                g()

            def main() -> None:
                f()
            """, "SPY0623", "no binding" },
        { "NonlocalOverModuleOnly", """
            z: int = 1

            def f() -> None:
                def g() -> None:
                    nonlocal z
                    z = 2
                g()

            def main() -> None:
                f()
            """, "SPY0623", "no binding" },
        { "NonlocalOutsideNestedFunction", """
            z: int = 1

            def f() -> None:
                nonlocal z
                z = 2

            def main() -> None:
                f()
            """, "SPY0623", "outside a nested function" },

        // Both ways, the function's own parameter, an enclosing modified parameter.
        { "BothWays", """
            x: int = 1

            def f() -> None:
                x: int = 2
                def g() -> None:
                    global x
                    nonlocal x
                g()

            def main() -> None:
                f()
            """, "SPY0623", "nonlocal and global" },
        { "OwnParameter", """
            x: int = 1

            def p(x: int) -> None:
                global x

            def main() -> None:
                p(2)
            """, "SPY0623", "parameter and global" },
        { "NonlocalOverRefParameter", """
            def f(n: ref int) -> None:
                def g() -> None:
                    nonlocal n
                    n = 2
                g()

            def main() -> None:
                k: int = 1
                f(ref k)
            """, "SPY0623", "'ref'" },
        // An `out` parameter the enclosing function assigns before the nested def: the declaration finds the
        // assignment's rebinding, whose ROOT is the parameter (the differential's NonlocalOverOutParameter, CS1628).
        { "NonlocalOverOutParameterAssignedFirst", """
            def f(p: out int) -> None:
                p = 0
                def g() -> None:
                    nonlocal p
                    p = 15
                g()

            def main() -> None:
                f(out r: int)
                print(r)
            """, "SPY0623", "'out'" },

        // Over a const or a let: SPY0225.
        { "GlobalOverConst", """
            const K: int = 3

            def f() -> None:
                global K
                K = 4

            def main() -> None:
                f()
            """, "SPY0225", "K" },
        { "NonlocalOverLet", """
            def v() -> None:
                let z = 1
                def w() -> None:
                    nonlocal z
                    z = 2
                w()

            def main() -> None:
                v()
            """, "SPY0225", "z" },
    };

    /// <summary>
    /// A binder refused under a declaration is reported at its name, not at the statement that holds it
    /// (an <c>except ... as</c> handler, a nested <c>def</c>): the location is where the fix goes.
    /// </summary>
    [Theory]
    [InlineData("ExceptTarget", "except ValueError as e:", "e:")]
    [InlineData("NestedDef", "def e() -> int:", "e()")]
    public void BinderRefusal_IsReportedAtTheName(string cell, string binderLine, string nameText)
    {
        var source = "e: int = 1\n\ndef f() -> None:\n    global e\n"
            + (cell == "ExceptTarget"
                ? "    try:\n        raise ValueError(\"v\")\n    " + binderLine + "\n        pass\n"
                : "    " + binderLine + "\n        return 2\n")
            + "\ndef main() -> None:\n    f()\n";
        var lines = source.Split('\n');
        var lineIndex = Array.FindIndex(lines, l => l.Contains(binderLine));
        var expectedColumn = lines[lineIndex].IndexOf(nameText, lines[lineIndex].IndexOf(' ', 4), StringComparison.Ordinal) + 1;

        var result = CompileAndExecute(source);

        var refusal = Assert.Single(result.RawDiagnostics, d => d.IsError && d.Code == "SPY0623");
        Assert.Equal((lineIndex + 1, expectedColumn), (refusal.Line, refusal.Column));
        // The rendered location reads the span when there is one, so a span must not start at the statement.
        var nameOffset = lines.Take(lineIndex).Sum(l => l.Length + 1) + expectedColumn - 1;
        Assert.True(refusal.Span is null || refusal.Span.Value.Start == nameOffset,
            cell + ": span starts at " + refusal.Span?.Start + ", the name at " + nameOffset);
    }

    [Theory]
    [MemberData(nameof(RefusalCells))]
    public void Declaration_Refuses(string cell, string source, string code, string fragment)
    {
        var result = CompileAndExecute(source);

        Assert.False(result.Success, cell + " compiled; output: " + result.StandardOutput);
        var all = string.Join(" | ", result.RawDiagnostics.Select(d => d.Code + " " + d.Message));
        Assert.True(
            result.RawDiagnostics.Any(d => d.IsError && d.Code == code && d.Message.Contains(fragment)),
            cell + ": expected " + code + " containing '" + fragment + "'; got " + all);
        // One refused declaration, one error: its stores and reads are not reported again (no SPY0200 on a read of
        // the name `global` would have created).
        Assert.True(result.RawDiagnostics.Count(d => d.IsError) == 1, cell + ": one refusal, one error; got " + all);
    }
}
