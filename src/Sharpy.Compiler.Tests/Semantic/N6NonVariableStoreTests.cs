using System;
using System.IO;
using System.Linq;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// N6's D4 (plan-074752; R-KY, R-LH; #2424): a store in any form, declared or not, to a name that is no
/// variable — a def, a class, struct, enum, union or interface, a type alias, an enclosing function's
/// nested def, an imported def or class, or an imported module's own name — is SPY0622, steered to
/// <c>let f = ...</c>. A bare <c>=</c> over a method's name in a method body is SPY0606 (R-LH). A
/// builtin's name stays a fresh local's to take, and the steer runs.
/// </summary>
public class N6NonVariableStoreTests : IntegrationTestBase
{
    public N6NonVariableStoreTests(ITestOutputHelper output) : base(output)
    {
    }

    private const string Kinds = """
        def answer() -> int:
            return 42

        class Box:
            pass

        struct Point:
            x: int

        enum Color:
            RED = 1

        interface Shape:
            def area(self) -> float: ...

        type Count = int

        def parse(s: str, r: out int) -> bool:
            r = 4
            return True

        """;

    private const string Main = "\ndef main() -> None:\n    pass\n";

    public static TheoryData<string, string, string, string> RefusalCells => new()
    {
        { "DefPlain", Kinds + "def f() -> None:\n    answer = 3\n" + Main, "SPY0622", "it is a function" },
        { "DefAugmented", Kinds + "def f() -> None:\n    answer += 3\n" + Main, "SPY0622", "it is a function" },
        { "ClassPlain", Kinds + "def f() -> None:\n    Box = 3\n" + Main, "SPY0622", "it is a class" },
        { "StructWalrus", Kinds + "def f() -> None:\n    if (Point := 3) > 0:\n        pass\n" + Main, "SPY0622", "it is a struct" },
        { "EnumTupleLeaf", Kinds + "def f() -> None:\n    a, Color = 1, 2\n    print(a)\n" + Main, "SPY0622", "it is an enum" },
        { "InterfaceStarHead", Kinds + "def f() -> None:\n    Shape, *rest = [1, 2]\n    print(rest)\n" + Main, "SPY0622", "it is an interface" },
        { "AliasPlain", Kinds + "def f() -> None:\n    Count = 3\n" + Main, "SPY0622", "it is a type alias" },
        { "DefOutArgument", Kinds + "def f() -> None:\n    parse(\"1\", out answer)\n" + Main, "SPY0622", "it is a function" },
        { "DeclaredDef", Kinds + "def f() -> None:\n    global answer\n    answer = 3\n" + Main, "SPY0622", "it is a function" },
        { "EnclosingNestedDef", "def f() -> None:\n    def g() -> int:\n        return 1\n    def h() -> None:\n        g = 3\n    h()\n" + Main, "SPY0622", "it is a function" },
        { "MethodNameInMethod", "class C:\n    def items(self) -> int:\n        return 1\n\n    def m(self) -> None:\n        items = 5\n" + Main, "SPY0606", "method 'items'" },
        { "StaticMethodNameInMethod", "class C:\n    @static\n    def make() -> int:\n        return 1\n\n    def m(self) -> None:\n        make = 5\n" + Main, "SPY0606", "method 'make'" },
    };

    [Theory]
    [MemberData(nameof(RefusalCells))]
    public void StoreToANonVariable_Refuses(string cell, string source, string code, string fragment)
    {
        var result = CompileAndExecute(source);

        Assert.False(result.Success, cell + " compiled; output: " + result.StandardOutput);
        var all = string.Join(" | ", result.RawDiagnostics.Select(d => d.Code + " " + d.Message));
        Assert.True(
            result.RawDiagnostics.Any(d => d.IsError && d.Code == code && d.Message.Contains(fragment)),
            cell + ": expected " + code + " containing '" + fragment + "'; got " + all);
        Assert.True(result.RawDiagnostics.Count(d => d.IsError) == 1, cell + ": one store, one diagnostic; got " + all);
    }

    [Fact]
    public void TheSteer_LetDeclaresANewLocal_Runs()
    {
        var result = CompileAndExecute("""
            def answer() -> int:
                return 42

            def main() -> None:
                let answer = 3
                print(answer)
            """);

        Assert.True(result.Success, string.Join(" | ", result.CompilationErrors));
        Assert.Equal("3\n", result.StandardOutput);
    }

    [Fact]
    public void ABuiltinsName_IsAFreshLocal()
    {
        var result = CompileAndExecute("""
            def f() -> int:
                abs = 3
                return abs

            def main() -> None:
                print(f())
            """);

        Assert.True(result.Success, string.Join(" | ", result.CompilationErrors));
        Assert.Equal("3\n", result.StandardOutput);
        Assert.DoesNotContain(result.RawDiagnostics, d => d.Code is "SPY0621" or "SPY0622");
    }

    /// <summary>An imported def, an imported class and an imported module's own name, through the project route.</summary>
    [Theory]
    [InlineData("from lib import helper", "helper = 3", "it is a function")]
    [InlineData("from lib import Thing", "Thing = 3", "it is a class")]
    [InlineData("import lib", "lib = 3", "it is a module")]
    public void StoreOverAnImportedNonVariable_Refuses(string import, string store, string fragment)
    {
        var projectDir = Path.Combine(Path.GetTempPath(), $"sharpy_n6_nonvar_{Guid.NewGuid():N}");
        Directory.CreateDirectory(projectDir);
        try
        {
            File.WriteAllText(Path.Combine(projectDir, "lib.spy"),
                "def helper() -> int:\n    return 1\n\nclass Thing:\n    pass\n");
            File.WriteAllText(Path.Combine(projectDir, "main.spy"),
                import + "\n\ndef f() -> None:\n    " + store + "\n\ndef main() -> None:\n    f()\n");

            var result = CompileAndExecuteProject(projectDir, "main.spy");
            var all = string.Join(" | ", result.RawDiagnostics.Select(d => d.Code + " " + d.Message));

            Assert.True(result.RawDiagnostics.Any(d => d.Code == "SPY0622" && d.Message.Contains(fragment)), all);
        }
        finally
        {
            try
            { Directory.Delete(projectDir, recursive: true); }
            catch (IOException)
            { }
        }
    }
}
