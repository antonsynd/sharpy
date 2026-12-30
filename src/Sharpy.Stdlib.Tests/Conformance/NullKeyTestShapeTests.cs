using System.Reflection;
using System.Reflection.Emit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.TestInfrastructure.Oracles;
using Xunit;

namespace Sharpy.Stdlib.Tests.Conformance;

/// <summary>
/// The null test of a dictionary key branches (#2999). <c>key is null</c> on an unconstrained type parameter
/// compiles to <c>box; ldnull; ceq</c>. CoreCLR drops that box in optimized code, Unity's Mono only where the
/// branch takes the boxed value itself, so any other shape allocates 24 bytes a lookup there. No test here can
/// observe Mono, hence the look at the IL. The method is compiled from its source with optimization, as the
/// shipped libraries are: the assemblies this test runs beside are Debug ones, whose store and load between the
/// box and the branch allocate on Mono whatever the source says.
/// </summary>
public class NullKeyTestShapeTests
{
    [Theory]
    [InlineData("src/Sharpy.Core/Partial.Dict/Dict.Storage.cs")]
    [InlineData("src/Sharpy.Stdlib/Collections/OrderedDict.cs")]
    public void IsNullKey_BranchesOnTheBoxedKey(string file)
    {
        string path = PythonInterpreter.FindRepoFile(file.Split('/'))
            ?? throw new FileNotFoundException($"{file} not found above the test binary.");
        MethodDeclarationSyntax method = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.Text == "IsNullKey");

        byte[] il = OptimizedIl(method.ToFullString());

        Assert.True(BranchesOnTheBox(il), $"{file}: IsNullKey does not branch on the boxed key: {Convert.ToHexString(il)}");
    }

    /// <summary>The control: the shape that allocated, and one that branches later on, are told apart from the right one.</summary>
    [Theory]
    [InlineData("static bool IsNullKey(K key) { if (key is null) { return true; } return false; }", true)]
    [InlineData("static bool IsNullKey(K key) => key is null;", false)]
    [InlineData("static bool IsNullKey(K key) { bool isNull = key is null; System.GC.KeepAlive(null); if (isNull) { return true; } return false; }", false)]
    public void TheCheck_TellsTheShapesApart(string method, bool branches)
        => Assert.Equal(branches, BranchesOnTheBox(OptimizedIl(method)));

    /// <summary>Whether the instruction after the box and its four-byte token is the branch.</summary>
    private static bool BranchesOnTheBox(byte[] il)
    {
        int box = Array.IndexOf(il, (byte)OpCodes.Box.Value);
        Assert.True(box >= 0, "no box: the key is tested in another way, and this guard needs another look");

        return new[] { OpCodes.Brtrue_S, OpCodes.Brfalse_S, OpCodes.Brtrue, OpCodes.Brfalse }
            .Any(branch => il[box + 5] == (byte)branch.Value);
    }

    private static byte[] OptimizedIl(string method)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            "NullKeyShape",
            new[] { CSharpSyntaxTree.ParseText($"public class Probe<K> {{ {method} }}") },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));

        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));

        return Assembly.Load(image.ToArray()).GetType("Probe`1")!
            .GetMethod("IsNullKey", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetMethodBody()!.GetILAsByteArray()!;
    }
}
