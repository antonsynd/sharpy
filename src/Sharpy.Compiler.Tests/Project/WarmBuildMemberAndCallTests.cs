using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Project;
using Sharpy.TestInfrastructure.Integration;
using Xunit;

namespace Sharpy.Compiler.Tests.Project;

/// <summary>
/// Member accesses and calls whose types come out of the incremental cache in a shape that the compiled
/// source does not give them. Each program builds cold; then <c>main.spy</c> alone is edited and built
/// warm, with the other file served from the cache.
/// </summary>
public class WarmBuildMemberAndCallTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"sharpy_warmcall_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// <c>E</c> derives from the class <c>Raw</c> of one .NET namespace. Its base comes back from the
    /// cache as a simple name and is bound to the enum <c>Raw</c> of another namespace, so the ancestor
    /// that is searched for <c>monday</c> has a discovered field of that name. The nested class of
    /// <c>E</c> keeps the walk over the receiver's own fields from answering first.
    /// </summary>
    [Fact]
    public void FieldOfAnAncestorBoundToAnEnum_BuildsWarmAsCold()
    {
        const string lib = "from Zlib.Aa import Raw\n\nclass E(Raw):\n    class monday:\n        x: int = 1\n    y: int = 2\n";
        const string before = "from Zlib.Bb import Raw\n\ndef main():\n    print(1)\n";
        const string after = "from Zlib.Bb import Raw\nfrom lib import E\n\ndef f(e: E) -> None:\n"
            + "    s: str = e.`monday`\n    print(s)\n\ndef main():\n    f(E())\n";

        BuildColdEditBuildWarm(Path.Combine(_tempDir, "enum_ancestor"), lib, before, after, TwoRawTypesAssembly())
            .Should().BeEmpty("a warm build accepts what the cold one accepts");
    }

    /// <summary>
    /// The project's path holds <c>|5|0)-></c>. A cached function type names the file of a user type by
    /// its raw path, and is split there (#2123): the type of <c>g</c> comes back with one parameter type
    /// and the variadic index 5, so a call with two arguments has none for the second.
    /// </summary>
    [SkippableFact]
    public void FunctionTypeSplitAtTheProjectPath_BuildsWarmAsCold()
    {
        CallAtProjectPath("a|5|0)->x").Should().BeEmpty("a warm build accepts what the cold one accepts");
    }

    /// <summary>
    /// The same split at <c>|-|-1)-></c> gives one parameter type and an optional count of -1. The warm
    /// build refuses the call, which is the defect of #2123; the report must not show the range "2 to 1".
    /// </summary>
    [SkippableFact]
    public void FunctionTypeSplitToANegativeOptionalCount_ReportsNoRange()
    {
        CallAtProjectPath("a|-|-1)->x").Should().ContainSingle(
                "#2123 splits the type wrongly; when that is cured, this program builds and the list is empty")
            .Which.Should().Contain("SPY0224").And.Contain("Function expects 1 arguments but got 2");
    }

    private IReadOnlyList<string> CallAtProjectPath(string directoryName)
    {
        Skip.If(OperatingSystem.IsWindows(), "Windows allows neither '|' nor '>' in a directory's name");

        const string lib = "class P:\n    x: int = 1\n\ng: (P, P) -> int = lambda p, q: p.x + q.x\n";
        const string before = "from lib import g, P\n\ndef main():\n    print(g(P(), P()))\n";

        return BuildColdEditBuildWarm(Path.Combine(_tempDir, directoryName), lib, before, before + "# edited\n");
    }

    /// <summary>The errors of the warm build.</summary>
    private static IReadOnlyList<string> BuildColdEditBuildWarm(
        string dir, string lib, string before, string after, params string[] references)
    {
        Directory.CreateDirectory(dir);
        var libPath = Path.Combine(dir, "lib.spy");
        var mainPath = Path.Combine(dir, "main.spy");
        File.WriteAllText(libPath, lib);

        ProjectCompilationResult Build(string main, bool incremental)
        {
            File.WriteAllText(mainPath, main);
            var config = new ProjectConfig
            {
                ProjectFilePath = Path.Combine(dir, "warm.spyproj"),
                ProjectDirectory = dir,
                RootNamespace = "Warm",
                SourceFiles = new List<string> { libPath, mainPath },
                Configuration = "Debug",
                References = references.ToList(),
            };
            var defaults = DefaultReferences.Resolve();
            DefaultReferences.ApplyTo(config, defaults);
            var options = CompilerOptionsFactory.ForProject(config, defaultReferences: defaults, incremental: incremental);
            return new Compiler(options, NullLogger.Instance).CompileProject(config);
        }

        Errors(Build(after, incremental: false)).Should().BeEmpty("the edited program builds cold");
        Errors(Build(before, incremental: true)).Should().BeEmpty("the first build fills the cache");

        var warm = Build(after, incremental: true);
        (warm.Metrics?.SkippedFiles.Select(Path.GetFileName) ?? Array.Empty<string?>())
            .Should().Equal(new[] { "lib.spy" }, "lib.spy, and it alone, is served from the cache (positive control)");
        var errors = Errors(warm);
        warm.Success.Should().Be(errors.Count == 0);
        return errors;
    }

    private static IReadOnlyList<string> Errors(ProjectCompilationResult result)
        => result.Diagnostics.GetAll().Where(d => d.IsError).Select(d => $"{d.Code} {d.FilePath}:{d.Line}: {d.Message}").ToList();

    /// <summary>A class and an enum of one simple name, in two namespaces.</summary>
    private string TwoRawTypesAssembly()
    {
        Directory.CreateDirectory(_tempDir);
        var name = $"Zlib_{Guid.NewGuid():N}";
        var path = Path.Combine(_tempDir, name + ".dll");
        var compilation = CSharpCompilation.Create(
            name,
            new[] { CSharpSyntaxTree.ParseText(
                "namespace Zlib.Aa { public class Raw { public string monday = \"raw-monday\"; } } "
                + "namespace Zlib.Bb { public enum Raw { monday } }") },
            IntegrationTestBase.GetSharedReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var emit = compilation.Emit(path);
        emit.Success.Should().BeTrue(string.Join("\n", emit.Diagnostics));
        return path;
    }
}
