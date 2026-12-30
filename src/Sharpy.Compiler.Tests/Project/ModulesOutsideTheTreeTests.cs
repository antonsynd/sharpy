using FluentAssertions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Project;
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

    private const string ThingsEntry =
        "from pkg.things import Thing, firsts\n\n\ndef main() -> None:\n    print(Thing(3), Thing(3).twice, firsts(3))\n";

    private static void Write(string directory, string relativePath, string source)
    {
        var path = Path.Combine(directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, source);
    }

    /// <summary>Builds the assembly too: the error of #3000 is the C# compiler's.</summary>
    private static CompilationResult Compile(string entryDirectory, string entry, params string[] modulePaths)
    {
        Write(entryDirectory, "main.spy", entry);
        var compiler = new Compiler(new CompilerOptions
        {
            References = new[] { SharpyCoreReference.Location },
            ModulePaths = modulePaths,
            OutputAssemblyPath = Path.Combine(entryDirectory, "out", "main.dll")
        });
        return compiler.Compile(entry, Path.Combine(entryDirectory, "main.spy"));
    }

    private CompilationResult CompileOk(string entry, params string[] modulePaths)
    {
        var result = Compile(_entryDirectory, entry, modulePaths);
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics.GetErrors().Select(d => d.Message)));
        return result;
    }

    private static string NamespaceOf(string csharp)
        => csharp.Split('\n').Single(l => l.StartsWith("namespace ", StringComparison.Ordinal))["namespace ".Length..].Trim();

    private static string[] NamespacesOf(CompilationResult result)
        => result.GeneratedCSharpFiles.Values.Select(NamespaceOf).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    [Fact]
    public void ADiscardInAnOutsideModule_Compiles()
    {
        Write(_moduleDirectory, "pkg/things.spy", Things);

        var result = CompileOk(ThingsEntry, _moduleDirectory);

        result.GeneratedCSharpFiles.Values.Should().Contain(c => c.Contains("_ = \"", StringComparison.Ordinal),
            "the docstring is emitted as the discard this test is about");
        NamespacesOf(result).Should().Equal("SharpyApp.Main", "SharpyApp.__Outside1.Pkg.Things");
        result.GeneratedCSharpFiles.Values.Should().Contain(
            c => c.Contains("\"pkg.things\"", StringComparison.Ordinal), "the module's name is the one it is imported by");
    }

    [Fact]
    public void AFolderCalledLikeANamespaceTheEmittedCodeReads_Compiles()
    {
        Write(_moduleDirectory, "sharpy/things.spy", Things);

        var result = CompileOk(ThingsEntry.Replace("pkg.things", "sharpy.things", StringComparison.Ordinal), _moduleDirectory);

        NamespacesOf(result).Should().Contain("SharpyApp.__Outside1.Sharpy_.Things");
    }

    /// <summary>The check for a package's own names reads the segment as it is emitted, with its underscore.</summary>
    [Fact]
    public void ATypeCalledLikeTheRenamedFolder_IsRefusedByTheFrontEnd()
    {
        Write(_moduleDirectory, "pkg/__init__.spy", "class `Sharpy_`:\n    pass\n");
        Write(_moduleDirectory, "pkg/sharpy/things.spy", Things);

        var result = Compile(_entryDirectory,
            "from pkg import `Sharpy_`\nfrom pkg.sharpy.things import firsts\n\n\ndef main() -> None:\n    print(firsts(1), `Sharpy_`())\n",
            _moduleDirectory);

        result.Diagnostics.GetErrors().Should().ContainSingle()
            .Which.Code.Should().Be(DiagnosticCodes.CodeGen.PackageModuleNameCollision);
    }

    [Fact]
    public void ModulesOfOneNameFromTwoPlaces_KeepApart()
    {
        const string Entry = "from pkg.things import f\nfrom other import f as g\n\n\ndef main() -> None:\n    print(f() + g())\n";
        var (first, second) = (Path.Combine(_moduleDirectory, "a"), Path.Combine(_moduleDirectory, "b"));
        Write(_entryDirectory, "pkg/things.spy", "def f() -> int:\n    return 1\n");
        Write(first, "unused.spy", "def f() -> int:\n    return 2\n");
        Write(second, "pkg/things.spy", "def f() -> int:\n    return 3\n");
        Write(second, "other.spy", "from .pkg.things import f as inner\n\n\ndef f() -> int:\n    return inner()\n");

        var result = CompileOk(Entry, first, second);
        NamespacesOf(result).Should().Equal(
            "SharpyApp.Main", "SharpyApp.Pkg.Things", "SharpyApp.__Outside2.Other", "SharpyApp.__Outside2.Pkg.Things");
        PublishedNameIn(result, "SharpyApp.Pkg.Things").Should().Be("pkg.things");
        PublishedNameIn(result, "SharpyApp.__Outside2.Pkg.Things").Should().Be("__Outside2.pkg.things",
            "whoever reads the assembly finds one module by each name, and pkg.things is the tree's");
        PublishedNameIn(result, "SharpyApp.__Outside2.Other").Should().Be("other");
        NamespacesOf(CompileOk(Entry, second, first)).Should().Contain(
            "SharpyApp.__Outside1.Pkg.Things", "the number is the folder's position");
    }

    private static string PublishedNameIn(CompilationResult result, string ns)
        => result.GeneratedCSharpFiles.Values.Single(c => NamespaceOf(c) == ns)
            .Split('\n').Single(l => l.Contains("SharpyModule(", StringComparison.Ordinal)).Split('"')[1];

    /// <summary>The entry point is published under no name, so <c>main</c> is free for a package.</summary>
    [Fact]
    public void APackageCalledLikeTheEntryPoint_KeepsItsName()
    {
        Write(_moduleDirectory, "main/__init__.spy", "def f() -> int:\n    return 1\n");
        Write(_moduleDirectory, "user.spy", "from .main import f\n\n\ndef g() -> int:\n    return f()\n");

        var result = CompileOk("from user import g\n\n\ndef main() -> None:\n    print(g())\n", _moduleDirectory);

        PublishedNameIn(result, "SharpyApp.__Outside1.Main").Should().Be("main");
    }

    /// <summary>The types of the entry point are published under <c>__main__</c>, so that name is taken.</summary>
    [Fact]
    public void APackageCalledDunderMain_IsNotTheEntryPoint()
    {
        Write(_moduleDirectory, "__main__/__init__.spy", "def f() -> int:\n    return 1\n");
        Write(_moduleDirectory, "user.spy", "from .__main__ import f\n\n\ndef g() -> int:\n    return f()\n");

        var result = CompileOk("from user import g\n\n\nclass Own:\n    pass\n\n\ndef main() -> None:\n    print(g())\n", _moduleDirectory);

        result.GeneratedCSharpFiles.Values.SelectMany(c => c.Split('\n'))
            .Where(l => l.Contains("SharpyModule(\"", StringComparison.Ordinal)).Select(l => l.Split('"')[1])
            .Should().BeEquivalentTo("__Outside1.__main__", "user");
    }

    [Fact]
    public void AModuleBesideAPackageOfAnotherPlace_IsNoCollision()
    {
        Write(_entryDirectory, "pkg.spy", "def f() -> int:\n    return 1\n");
        Write(_moduleDirectory, "pkg/things.spy", Things);
        Write(_moduleDirectory, "user.spy", "from .pkg.things import firsts\n\n\ndef g() -> int:\n    return len(firsts(2))\n");

        var result = CompileOk(
            "from pkg import f\nfrom user import g\n\n\ndef main() -> None:\n    print(f() + g())\n", _moduleDirectory);

        NamespacesOf(result).Should().Equal(
            "SharpyApp.Main", "SharpyApp.Pkg", "SharpyApp.__Outside1.Pkg.Things", "SharpyApp.__Outside1.User");
    }

    /// <summary>
    /// A relative import may climb out of the <c>-m</c> folder. The file is named below its own folder,
    /// numbered after the <c>-m</c> folders.
    /// </summary>
    [Fact]
    public void AFileOutsideEveryModuleFolder_IsNamedBelowItsOwn()
    {
        Write(_moduleDirectory, "above.spy", "def f() -> int:\n    \"\"\"Doc.\"\"\"\n    return 1\n");
        Write(_moduleDirectory, "deep/climber.spy", "from ..above import f\n\n\ndef g() -> int:\n    return f()\n");

        var result = CompileOk(
            "from climber import g\n\n\ndef main() -> None:\n    print(g())\n", Path.Combine(_moduleDirectory, "deep"));

        NamespacesOf(result).Should().Equal(
            "SharpyApp.Main", "SharpyApp.__Outside1.Climber", "SharpyApp.__Outside2.Above");
    }

    [Fact]
    public void TheSameSourcesInOtherFolders_GiveTheSameCSharp()
    {
        string[] Emit(string place)
        {
            var modules = Path.Combine(_moduleDirectory, place, "lib");
            Write(modules, "pkg/things.spy", Things);
            var result = Compile(Path.Combine(_entryDirectory, place), ThingsEntry, modules);
            result.Success.Should().BeTrue();
            var texts = result.GeneratedCSharpFiles.Values
                // #line names the source file by its full path; it goes into the debug information only.
                .Select(c => string.Join("\n", c.Split('\n').Where(l => !l.TrimStart().StartsWith("#line", StringComparison.Ordinal))))
                .OrderBy(c => c, StringComparer.Ordinal).ToArray();
            texts.Should().NotContain(c => c.Contains("sharpy_outside_", StringComparison.OrdinalIgnoreCase)
                || c.Contains("SharpyOutside", StringComparison.OrdinalIgnoreCase), "no folder above the roots is in it");
            return texts;
        }

        Emit("someone/one").Should().Equal(Emit("someone_else/two/three"));
    }

    [Fact]
    public void OutsideModulesThatMangleAlike_AreRefused()
    {
        Write(_moduleDirectory, "my_lib/things.spy", "def f() -> int:\n    return 2\n");
        Write(_moduleDirectory, "MyLib/things.spy", "def f() -> int:\n    return 3\n");

        var result = Compile(_entryDirectory,
            "from my_lib.things import f\nfrom MyLib.things import f as g\n\n\ndef main() -> None:\n    print(f() + g())\n",
            _moduleDirectory);

        result.Success.Should().BeFalse();
        result.Diagnostics.GetErrors().Should().Contain(
            d => d.Code == DiagnosticCodes.CodeGen.PackageModuleNameCollision, "never two modules in one namespace");
    }

    /// <summary>
    /// The numbers of the folders are in the names, so the incremental cache must not outlive a change of
    /// them. The order of the source files does not matter.
    /// </summary>
    [Fact]
    public void TheCacheFacts_ChangeWithTheOutsideFolders()
    {
        var root = Path.GetPathRoot(Path.GetFullPath(_entryDirectory))!;
        string FactsBeside(string inTree, params string[] outside) => IncrementalCompilationCache.ProjectFactsOf(new ProjectConfig
        {
            ProjectFilePath = Path.Combine(root, "app", "app.spyproj"),
            ProjectDirectory = Path.Combine(root, "app"),
            RootNamespace = "App",
            SourceFiles = outside.Select(o => Path.Combine(root, o, "x.spy"))
                .Prepend(Path.Combine(root, "app", inTree)).Prepend(Path.Combine(root, "app", "main.spy")).ToList()
        });
        string Facts(params string[] outside) => FactsBeside("other.spy", outside);

        Facts("one", "two").Should().Be(Facts("two", "one")).And.NotBe(Facts("two"));
        FactsBeside("x.spy", "one").Should().NotBe(Facts("one"), "the tree's x takes the name of the outside one");
    }
}
