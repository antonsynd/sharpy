using FluentAssertions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.TestInfrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Project;

/// <summary>
/// An entry file whose <c>-m</c> folder shares no parent with it but the root of the file system
/// (#3000). The entry lies in the temporary directory and the modules beside the test assembly: two
/// trees on macOS and Linux, two drives on a Windows runner.
/// </summary>
public sealed class ModulesOutsideTheTreeTests : IDisposable
{
    private readonly string _entryDirectory =
        Path.Combine(Path.GetTempPath(), "sharpy_outside_" + Guid.NewGuid().ToString("N"));

    private readonly string _moduleDirectory =
        Path.Combine(AppContext.BaseDirectory, "sharpy_outside_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var directory in new[] { _entryDirectory, _moduleDirectory })
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    private const string Things =
        "class Thing:\n    n: int\n\n    def __init__(self, n: int):\n        self.n = n\n\n"
        + "    property get twice(self) -> int:\n        \"\"\"Two of them.\"\"\"\n        return self.n * 2\n\n\n"
        + "def firsts(n: int) -> list[int]:\n    return [i for i in range(n)]\n";

    private static void Write(string directory, string relativePath, string source)
    {
        var path = Path.Combine(directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, source);
    }

    private CompilationResult Compile(string entry, params string[] modulePaths)
    {
        Write(_entryDirectory, "main.spy", entry);
        var entryPath = Path.Combine(_entryDirectory, "main.spy");
        var compiler = new Compiler(new CompilerOptions
        {
            References = new[] { SharpyCoreReference.Location },
            ModulePaths = modulePaths,
            // The error of #3000 is the C# compiler's, so the assembly has to be built.
            OutputAssemblyPath = Path.Combine(_entryDirectory, "out", "main.dll")
        });
        return compiler.Compile(entry, entryPath);
    }

    private static string NamespaceOf(CompilationResult result, string module)
        => result.GeneratedCSharpFiles.Single(f => Path.GetFileNameWithoutExtension(f.Key) == module).Value
            .Split('\n').Single(l => l.StartsWith("namespace ", StringComparison.Ordinal))["namespace ".Length..].Trim();

    /// <summary>The second row: folders above the <c>-m</c> folder named like namespaces the emitted code reads.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("system/sharpy")]
    public void ADiscardInAnOutsideModule_Compiles(string above)
    {
        var modulePath = Path.Combine(_moduleDirectory, above);
        Write(modulePath, "pkg/things.spy", Things);

        var result = Compile(
            "from pkg.things import Thing, firsts\n\n\ndef main() -> None:\n    print(Thing(3).twice, firsts(3))\n", modulePath);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics.GetErrors().Select(d => d.Message)));
        result.GeneratedCSharpFiles.Values.Should().Contain(c => c.Contains("_ = \"", StringComparison.Ordinal),
            "the docstring is emitted as the discard this test is about");
        NamespaceOf(result, "main").Should().Be("SharpyApp.Main", "a module inside the tree keeps its name");
        NamespaceOf(result, "things").Should().StartWith("SharpyApp.__Outside.").And.EndWith(".Pkg.Things");
    }

    [Fact]
    public void OutsideModulesOfOneName_KeepApart()
    {
        Write(_entryDirectory, "things.spy", "def f() -> int:\n    return 1\n");
        Write(_moduleDirectory, "a/one/things.spy", "def f() -> int:\n    return 2\n");
        Write(_moduleDirectory, "b/two/things.spy", "def f() -> int:\n    return 3\n");
        const string Entry = "from things import f\nfrom one.things import f as g\nfrom two.things import f as h\n\n\n"
            + "def main() -> None:\n    print(f() + g() + h())\n";

        string[] Namespaces()
        {
            var result = Compile(Entry, Path.Combine(_moduleDirectory, "a"), Path.Combine(_moduleDirectory, "b"));
            result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics.GetErrors().Select(d => d.Message)));
            return result.GeneratedCSharpFiles.Values
                .Select(c => c.Split('\n').Single(l => l.StartsWith("namespace ", StringComparison.Ordinal)))
                .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        }

        var first = Namespaces();
        first.Should().HaveCount(4).And.OnlyHaveUniqueItems();
        Namespaces().Should().Equal(first, "a second build gives the same names");
    }

    [Fact]
    public void OutsideModulesThatMangleAlike_AreRefused()
    {
        Write(_moduleDirectory, "my_lib/things.spy", "def f() -> int:\n    return 2\n");
        Write(_moduleDirectory, "MyLib/things.spy", "def f() -> int:\n    return 3\n");

        var result = Compile(
            "from my_lib.things import f\nfrom MyLib.things import f as g\n\n\ndef main() -> None:\n    print(f() + g())\n",
            _moduleDirectory);

        result.Success.Should().BeFalse();
        result.Diagnostics.GetErrors().Should().Contain(
            d => d.Code == DiagnosticCodes.CodeGen.PackageModuleNameCollision, "never two modules in one namespace");
    }
}
