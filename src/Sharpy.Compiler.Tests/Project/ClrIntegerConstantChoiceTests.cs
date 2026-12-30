using System.Text;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Project;

/// <summary>
/// Which overload of a CLR method an integer constant selects, with C# as the judge: for every pair of
/// number types, declared in either order, the C# compiler is asked the same call, and the checker has to
/// agree. C# binds the emitted call again, so a different answer types the result wrongly without a word.
/// </summary>
public sealed class ClrIntegerConstantChoiceTests : IDisposable
{
    private static readonly string[] Types =
    {
        "sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "decimal",
        "int?", "uint?", "object",
    };

    private readonly ITestOutputHelper _output;
    private readonly string _dir = Directory.CreateTempSubdirectory("sharpy-constants-").FullName;

    public ClrIntegerConstantChoiceTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static IEnumerable<(string Name, string First, string Second)> Pairs()
        => from i in Enumerable.Range(0, Types.Length)
           from j in Enumerable.Range(0, Types.Length)
           where i != j
           select ($"P{i}x{j}", Types[i], Types[j]);

    private static string LibrarySource()
    {
        var source = new StringBuilder("namespace Pairs {\npublic class A {}\npublic class B {}\n");
        foreach (var (name, first, second) in Pairs())
            source.AppendLine($"public class {name} {{ public static A F({first} x) => new A(); public static B F({second} x) => new B(); }}");
        source.AppendLine("public class Crossed { public static A F(int x, ulong y) => new A(); public static B F(long x, long y) => new B(); }");
        return source.Append('}').ToString();
    }

    /// <summary>What C# answers for each pair: "A", "B", or null where it refuses the call.</summary>
    private Dictionary<string, string?> AskCSharp(string argument)
    {
        var calls = string.Join("\n", Pairs().Select(p => $"{p.Name}.F({argument});"));
        var tree = CSharpSyntaxTree.ParseText(
            $"using Pairs; class Ask {{ const int K = 5; void M(bool g, int n) {{\n{calls}\n}} }}");
        var compilation = CSharpCompilation.Create(
            "Ask", new[] { tree, CSharpSyntaxTree.ParseText(LibrarySource()) },
            IntegrationTestBase.GetSharedReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var model = compilation.GetSemanticModel(tree);
        return tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().ToDictionary(
            call => ((MemberAccessExpressionSyntax)call.Expression).Expression.ToString(),
            call => (model.GetSymbolInfo(call).Symbol as IMethodSymbol)?.ReturnType.Name);
    }

    private ProjectCompilationHelper Project(IEnumerable<string> statements)
    {
        var path = Path.Combine(_dir, "Pairs.dll");
        if (!File.Exists(path))
        {
            var emit = CSharpCompilation.Create(
                "Pairs", new[] { CSharpSyntaxTree.ParseText(LibrarySource()) },
                IntegrationTestBase.GetSharedReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(path);
            emit.Success.Should().BeTrue(string.Join("\n", emit.Diagnostics));
        }

        var main = $"from pairs import A, B, Crossed, {string.Join(", ", Pairs().Select(p => p.Name))}\n"
            + "const K: int = 5\n"
            + "def main() -> None:\n    n: int = 5\n    g: bool = n == 5\n    "
            + string.Join("\n    ", statements) + "\n";
        var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("PairsUse").WithEntryPoint("main.spy").WithOutputType("exe").WithAssemblyReference(path);
        helper.AddSourceFile("main.spy", main, isEntryPoint: true);
        helper.CreateProjectFile();
        return helper;
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("0x7F", "0x7F")]
    [InlineData("-1", "-1")]
    [InlineData("200", "200")]
    [InlineData("40000", "40000")]
    [InlineData("70000", "70000")]
    [InlineData("5L", "5L")]
    [InlineData("-5L", "-5L")]
    [InlineData("3000000000", "3000000000L")]
    [InlineData("K", "K")]
    [InlineData("(K + 1) * 2", "(K + 1) * 2")]
    [InlineData("n", "n")]
    [InlineData("1 if g else 2", "g ? 1 : 2")]
    public void TheOverloadCSharpPicks_IsTheOneTheCheckerPicks(string argument, string inCSharp)
    {
        var answers = AskCSharp(inCSharp);
        answers.Should().HaveCount(Types.Length * (Types.Length - 1));
        answers.Values.Should().Contain("A").And.Contain("B");

        // Annotated with C#'s answer: another choice of the checker is SPY0220, of Roslyn's SPY0908.
        using var helper = Project(answers.Where(a => a.Value != null)
            .Select(a => $"r{a.Key}: {a.Value} = {a.Key}.f({argument})"));
        var result = helper.Compile();
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics.GetErrors().Select(e => e.Message)));
    }

    /// <summary>Where C# refuses, so does the checker, rather than leave it to the generated code.</summary>
    [Theory]
    [InlineData("-1")]
    [InlineData("70000")]
    [InlineData("5L")]
    [InlineData("n")]
    public void WhatCSharpRefuses_IsRefused(string argument)
    {
        var refused = AskCSharp(argument).Where(a => a.Value == null).Select(a => $"{a.Key}.f({argument})").ToList();
        refused.Should().NotBeEmpty();

        using var helper = Project(refused);
        var errors = helper.Compile().Diagnostics.GetErrors().ToList();
        errors.Should().HaveCount(refused.Count).And.OnlyContain(e => e.Code != "SPY0908");
    }

    /// <summary>The first argument fits the first overload better and the second the other one, as in C#.</summary>
    [Fact]
    public void ConstantsThatDisagree_AreAmbiguous()
    {
        using var helper = Project(new[] { "Crossed.f(1, 1)" });
        helper.Compile().Diagnostics.GetErrors().Should().ContainSingle().Which.Code.Should().Be("SPY0601");
    }

    /// <summary>The same rule for an instance method, a constructor and a real .NET type.</summary>
    [Fact]
    public void AnOrdinaryDotNetType_TakesAConstant()
    {
        using var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("PairsUse").WithEntryPoint("main.spy").WithOutputType("exe");
        helper.AddSourceFile("main.spy",
            "from system.numerics import BigInteger\n\ndef main() -> None:\n    big = BigInteger(7)\n"
            + "    print(big.compare_to(1), big.equals(7), BigInteger(0xFF))\n", isEntryPoint: true);
        helper.CreateProjectFile();
        var result = helper.CompileAndExecute();
        result.Success.Should().BeTrue(string.Join("\n", result.CompilationErrors));
        result.StandardOutput.Should().Be("1 True 255\n");
    }
}
