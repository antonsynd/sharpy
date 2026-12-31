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
        source.AppendLine("public class Gen<V> { public A F(V x, byte y) => new A(); public B F(long x, long y) => new B(); }");
        source.AppendLine("public class Bound<V> where V : System.IDisposable { public A F(V x, byte y) => new A(); public B F(long x, long y) => new B(); }");
        source.AppendLine("public class Chars { public static A F(sbyte x, char y) => new A(); public static B F(float x, string y) => new B(); }");
        source.AppendLine("public class Words { public static A F(short x, string y) => new A(); public static B F(ushort x, string y) => new B(); }");
        source.AppendLine("public class Flags { public static A F(short x, bool y) => new A(); public static B F(ushort x, bool y) => new B(); }");
        source.AppendLine("public class Days { public static A F(short x) => new A(); public static B F(ushort x) => new B(); public static B F(System.DayOfWeek x) => new B(); }");
        source.AppendLine("public class Twice<V> { public A F(V x) => new A(); public B F(long x) => new B(); public B F(byte x) => new B(); }");
        source.AppendLine("public class Tied { public static A F(short x, ushort y) => new A(); public static B F(ushort x, short y) => new B(); }");
        source.AppendLine("public class ByRef { public static A F(in int x) => new A(); public static B F(byte x) => new B(); }");
        source.AppendLine("public class Spans { public static A F(params System.ReadOnlySpan<int> x) => new A(); public static B F(byte x) => new B(); }");
        source.AppendLine("public class RefTwo { public static A F(ref int x, byte y) => new A(); public static B F(long x, long y) => new B(); }");
        source.AppendLine("public class InTwo { public static A F(in long x, byte y) => new A(); public static B F(byte x, int y) => new B(); }");
        source.AppendLine("public class SpanTwo { public static A F(System.ReadOnlySpan<int> x, byte y) => new A(); public static B F(long x, long y) => new B(); }");
        source.AppendLine("public class TypeTwo { public static A F(System.Type x, byte y) => new A(); public static B F(long x, long y) => new B(); }");
        source.AppendLine("public class OpenTwo { public static A F(uint x, long y) => new A(); public static B F(string x, byte y) => new B(); }");
        source.AppendLine("public class OwnTwo { public static A F(System.IFormatProvider x, byte y) => new A(); public static B F(object x, long y) => new B(); }");
        source.AppendLine("public class Whole { public static A F(ulong x) => new A(); public static B F(object x) => new B(); }");
        source.AppendLine("public class Open { public uint Get(int x) => 7; public double Get(string x) => 7; }");
        source.AppendLine("public class Signs { public static A F(int x) => new A(); public static B F(uint x) => new B(); }");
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

        var main = "from system import Math, IDisposable\nfrom system.numerics import BitOperations\n"
            + $"from pairs import A, B, Crossed, Gen, Bound, Chars, Words, Flags, Days, Twice, Tied, ByRef, Spans, RefTwo, InTwo, SpanTwo, TypeTwo, OpenTwo, OwnTwo, Whole, Open, Signs, {string.Join(", ", Pairs().Select(p => p.Name))}\n"
            + "const K: int = 5\nconst U: uint32 = 0x80000000\nconst W: uint32 = 1\nconst X: uint32 = 3\nconst N: int = -3\nclass Own:\n    pass\nclass Closer(IDisposable):\n    def dispose(self) -> None:\n        pass\n"
            + "def main() -> None:\n    tiny: uint8 = 5\n    n: int = 5\n    g: bool = n == 5\n    "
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
    [InlineData("5 + 3000000000", "5 + 3000000000L")]
    [InlineData("1 << 3", "1 << 3")]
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

    /// <summary>
    /// A call with a formal nothing here can judge, with an argument that is no plain value, or with a shift
    /// that C# computes differently (<c>P1x6</c> takes <c>byte</c> or <c>long</c>) is chosen without the
    /// constant, as before, and so is one with an unsuffixed literal above <c>int32</c>.
    /// </summary>
    [Theory]
    [InlineData("r: A = ByRef.f(1)")]
    [InlineData("r: A = Spans.f(1)")]
    [InlineData("r: B = Signs.f(Open().get(1))")]
    [InlineData("r: B = P1x6.f(256 >> 32)")]
    [InlineData("r: B = Whole.f((U >> 32) * -1L)")]
    [InlineData("r: B = Whole.f((W << 32) - 2L)")]
    [InlineData("r: B = RefTwo.f(1, 1)")]
    [InlineData("r: B = InTwo.f(1, 1)")]
    [InlineData("r: B = SpanTwo.f(1, 1)")]
    [InlineData("r: B = TypeTwo.f(1, 1)")]
    [InlineData("r: B = Gen[Own]().f(1, 1)")]
    [InlineData("r: B = Bound[Closer]().f(1, 1)")]
    [InlineData("r: B = Chars.f(1, \"a\")")]
    [InlineData("r: A = Words.f(1, \"a\")")]
    [InlineData("r: A = Flags.f(1, True)")]
    [InlineData("r: A = OpenTwo.f(Open().get(1), 1)")]
    [InlineData("r: B = OwnTwo.f(Own(), 1)")]
    [InlineData("r: B = P5x6.f(3000000000)")]
    [InlineData("r: B = Whole.f((X << 31) - 5000000000L)")]
    [InlineData("r: B = P1x13.f(-4 - ((N << 31) >> 30))")]
    [InlineData("r: B = P5x9.f(3000000000)")]
    [InlineData("r: uint32 = BitOperations.rotate_left(0x80000001, 4)")]
    [InlineData("r: int64 = Math.max(1, 3000000000)")]
    [InlineData("r: int64 = Math.min(tiny, 0xFFFFFFFF)")]
    public void AConstantRule_DoesNotGuess(string statement)
    {
        using var helper = Project(new[] { statement });
        var result = helper.Compile();
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics.GetErrors().Select(e => e.Message)));
    }

    /// <summary>The first argument fits the first overload better and the second the other one, as in C#.</summary>
    [Theory]
    [InlineData("Crossed.f(1, 1)")]
    [InlineData("Tied.f(tiny, 1)")]
    [InlineData("Days.f(0)")]
    [InlineData("Twice[int64]().f(5)")]
    public void ArgumentsThatDisagree_AreAmbiguous(string call)
    {
        using var helper = Project(new[] { call });
        helper.Compile().Diagnostics.GetErrors().Should().ContainSingle().Which.Code.Should().Be("SPY0601");
    }

    /// <summary>The same rule for ordinary .NET methods.</summary>
    [Fact]
    public void AnOrdinaryDotNetType_TakesAConstant()
    {
        using var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("PairsUse").WithEntryPoint("main.spy").WithOutputType("exe");
        helper.AddSourceFile("main.spy",
            "from system import Math\nfrom system.numerics import BitOperations\n\ndef main() -> None:\n"
            + "    u: uint32 = 7\n    m: uint32 = Math.max(u, 1)\n    r: uint32 = BitOperations.rotate_left(0x80000001, 4)\n"
            + "    print(m, r, BitOperations.leading_zero_count(0xFFFFFFFF))\n", isEntryPoint: true);
        helper.CreateProjectFile();
        var result = helper.CompileAndExecute();
        result.Success.Should().BeTrue(string.Join("\n", result.CompilationErrors));
        result.StandardOutput.Should().Be("7 24 0\n");
    }
}
