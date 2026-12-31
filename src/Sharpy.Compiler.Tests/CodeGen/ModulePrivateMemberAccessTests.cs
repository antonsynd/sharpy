using FluentAssertions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// A module's own <c>__name</c> member is in reach everywhere in that module and nowhere else (#2998).
///
/// <para>Types are emitted BESIDE the module's members class, not inside it, so a C# <c>private</c>
/// member was out of reach of the module's own classes (CS0122 behind SPY0908). It is emitted
/// <c>internal</c>, and the refusal towards other modules is the front end's alone.</para>
///
/// <para><b>Inside cells:</b> member {function, generic function, function-style property, auto
/// property} × reader {class, struct, class in a class, module function}, plus the function as a value
/// and in a lambda. <b>Outside cells:</b> the same members × {<c>lib.x</c>, <c>lib.x</c> in a class,
/// <c>lib.x</c> as a value, a store, an augmented store,
/// <c>from lib import x</c>, the same with <c>as</c>}, all SPY0283, with the
/// single underscore as the control that runs.</para>
/// </summary>
public class ModulePrivateMemberAccessTests : IntegrationTestBase
{
    public ModulePrivateMemberAccessTests(ITestOutputHelper output) : base(output) { }

    private static readonly (string Kind, string Declaration, string Read)[] Members =
    {
        ("function", "def NAME(n: int) -> int:\n    return n * 2\n", "NAME(4)"),
        ("generic function", "def NAME[T](n: T) -> T:\n    return n\n", "NAME(8)"),
        ("property", "property get NAME() -> int:\n    return 8\n", "NAME"),
        ("auto property", "property NAME: int = 8\n", "NAME"),
    };

    private static readonly (string Kind, string Source, string Call)[] Readers =
    {
        ("class", "class Box:\n    def get(self) -> int:\n        return READ\n", "Box().get()"),
        ("struct", "struct Box:\n    x: int = 1\n\n    def get(self) -> int:\n        return READ\n", "Box().get()"),
        ("nested class", "class Box:\n    class Inner:\n        def get(self) -> int:\n            return READ\n",
            "Box.Inner().get()"),
        ("module function", "def get() -> int:\n    return READ\n", "get()"),
    };

    public static IEnumerable<object[]> InsideCells() =>
        from member in Members
        from reader in Readers
        select new object[] { member.Kind, reader.Kind };

    [Theory]
    [MemberData(nameof(InsideCells))]
    public void PrivateModuleMember_IsReadInItsOwnModule(string memberKind, string readerKind)
    {
        var member = Members.Single(m => m.Kind == memberKind);
        var reader = Readers.Single(r => r.Kind == readerKind);
        var source = (member.Declaration + "\n\n" + reader.Source.Replace("READ", member.Read, StringComparison.Ordinal)
                + $"\n\ndef main() -> None:\n    print({reader.Call})\n")
            .Replace("NAME", "__hidden", StringComparison.Ordinal);

        var result = CompileAndExecute(source);

        result.Success.Should().BeTrue(source + "\n" + string.Join("\n", result.CompilationErrors));
        result.StandardOutput.Should().Be("8\n");
    }

    [Theory]
    [InlineData("apply(__twice)")]
    [InlineData("apply(lambda n: __twice(n))")]
    public void PrivateModuleFunction_AsAValueInAClass(string read)
    {
        var source = "def __twice(n: int) -> int:\n    return n * 2\n\n\n"
            + "def apply(f: (int) -> int) -> int:\n    return f(4)\n\n\n"
            + $"class Box:\n    def get(self) -> int:\n        return {read}\n\n\n"
            + "def main() -> None:\n    print(Box().get())\n";

        var result = CompileAndExecute(source);

        result.Success.Should().BeTrue(string.Join("\n", result.CompilationErrors));
        result.StandardOutput.Should().Be("8\n");
    }

    private static readonly (string Kind, string Source)[] Outsiders =
    {
        ("qualified", "import lib\n\n\ndef main() -> None:\n    print(lib.READ)\n"),
        ("qualified in a class", "import lib\n\n\nclass Box:\n    def get(self) -> int:\n        return lib.READ\n\n\n"
            + "def main() -> None:\n    print(Box().get())\n"),
        ("as a value", "import lib\n\n\ndef main() -> None:\n    held = lib.NAME\n    print(8)\n"),
        ("stored", "import lib\n\n\ndef main() -> None:\n    lib.NAME = 3\n    print(8)\n"),
        ("augmented", "import lib\n\n\ndef main() -> None:\n    lib.NAME += 3\n    print(8)\n"),
        ("from-import", "from lib import NAME\n\n\ndef main() -> None:\n    print(READ)\n"),
        ("from-import as", "from lib import NAME as other\n\n\ndef main() -> None:\n    print(8)\n"),
    };

    /// <summary>
    /// Every member × every way in. A generic function has no value form, private or not, and only an
    /// auto property can be stored.
    /// </summary>
    public static IEnumerable<object[]> OutsideCells() =>
        from member in Members
        from outsider in Outsiders
        where !(member.Kind == "generic function" && outsider.Kind == "as a value")
            && (member.Kind == "auto property" || outsider.Kind is not ("stored" or "augmented"))
        select new object[] { member.Kind, outsider.Kind };

    [Theory]
    [MemberData(nameof(OutsideCells))]
    public void PrivateModuleMember_IsRefusedInAnotherModule(string memberKind, string outsiderKind)
    {
        var errors = CompileOutside(memberKind, outsiderKind, "__hidden", out var success);

        success.Should().BeFalse();
        var expected = outsiderKind.StartsWith("from-import", StringComparison.Ordinal)
            ? "Cannot import private symbol '__hidden' from module 'lib'"
            : "Cannot access private symbol '__hidden' of module 'lib'";
        errors.Should().ContainSingle(e => e.Code == DiagnosticCodes.Semantic.AccessViolation)
            .Which.Message.Should().StartWith(expected);
        errors.Should().NotContain(e => e.Code == "SPY0908", "the C# compiler is not the one to refuse it");
    }

    [Theory]
    [MemberData(nameof(OutsideCells))]
    public void SingleUnderscoreModuleMember_IsReadInAnotherModule(string memberKind, string outsiderKind)
    {
        var errors = CompileOutside(memberKind, outsiderKind, "_shared", out var success);

        success.Should().BeTrue(string.Join("\n", errors.Select(e => e.Message)));
    }

    private const string DecoratedLibrary = """
        @public
        property __auto: int = 17

        @public
        property get __computed() -> int:
            return 18

        _kept: int = 1

        @public
        property get __readable() -> int:
            return _kept

        property set __readable(value: int):
            global _kept
            _kept = value

        property set __writable(value: int):
            global _kept
            _kept = value

        @public
        property get __writable() -> int:
            return _kept

        property get guarded() -> int:
            return _kept

        @private
        property set guarded(value: int):
            global _kept
            _kept = value

        property __hidden: int = 19

        property auto_first: int = 0

        @private
        property get auto_first() -> int:
            return 1

        @private
        property get auto_last() -> int:
            return 1

        property auto_last: int = 0

        class Lent:
            def __enter__(self) -> int:
                return 5

            def __exit__(self) -> None:
                pass

        """;

    /// <summary>
    /// A decorator overrides the underscores, and access modifiers apply per accessor: a store asks for the
    /// setter's level, a read and a from-import for the getter's, in either order of the two halves. An auto
    /// property stands for the accessors that are not declared on their own. A loop's or a with's target is
    /// a store like an assignment's.
    /// </summary>
    [Theory]
    [InlineData("print(lib.__auto, lib.__computed, lib.__readable, lib.__writable, lib.guarded)", null)]
    [InlineData("lib.__readable = 3", "__readable")]
    [InlineData("lib.__writable = 3", "__writable")]
    [InlineData("lib.guarded = 3", "guarded")]
    [InlineData("lib.guarded += 3", "guarded")]
    [InlineData("lib.guarded, n = 3, 4", "guarded")]
    [InlineData("lib.auto_first = 3", null)]
    [InlineData("lib.auto_last = 3", null)]
    [InlineData("print(lib.auto_first)", "auto_first")]
    [InlineData("print(lib.auto_last)", "auto_last")]
    [InlineData("for lib.auto_first in [3]:\n        pass", null)]
    [InlineData("for lib.guarded in [3]:\n        pass", "guarded")]
    [InlineData("for n, lib.guarded in [(3, 4)]:\n        pass", "guarded")]
    [InlineData("with lib.Lent() as lib.auto_first:\n        pass", null)]
    [InlineData("with lib.Lent() as lib.guarded:\n        pass", "guarded")]
    [InlineData("print(lib.__hidden)", "__hidden")]
    [InlineData("lib.__hidden += 3", "__hidden")]
    [InlineData("from lib import __auto", null)]
    [InlineData("from lib import __readable", null)]
    [InlineData("from lib import __hidden", "__hidden")]
    public void AnAccessorsDecorator_DecidesOverItsName(string use, string? refused)
    {
        var isImport = use.StartsWith("from ", StringComparison.Ordinal);
        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("DecoratedMembers")
            .AddSourceFile("lib.spy", DecoratedLibrary)
            .AddSourceFile("main.spy", (isImport ? use : "import lib")
                + "\n\n\ndef main() -> None:\n    n = 1\n    print(n)\n" + (isImport ? "" : $"    {use}\n"))
            .CreateProjectFile();

        var result = helper.Compile();
        var errors = result.Diagnostics.GetErrors().ToList();

        if (refused == null)
        {
            result.Success.Should().BeTrue(string.Join("\n", errors.Select(e => e.Message)));
            return;
        }

        errors.Should().ContainSingle().Which.Code.Should().Be(DiagnosticCodes.Semantic.AccessViolation);
        errors[0].Message.Should().Contain($"private symbol '{refused}'");
    }

    private const string ShadowedLibrary = "NAME: int = 7\nproperty NAMEq: int = 7\n\n\ndef NAMEf() -> int:\n    return 7\n\n\n"
        + "def total() -> int:\n    return NAME + NAMEq\n";

    private const string Shadowing = """
        import lib


        class Other:
            NAME: int = 4
            property NAMEq: int = 4

            def NAMEf(self) -> int:
                return 4

            def parameter(self, lib: Other) -> None:
                print(lib.NAME, lib.NAMEq, lib.NAMEf())

            def local(self) -> None:
                let lib = Other()
                lib.NAME = 5
                lib.NAMEq += 1
                print(lib.NAME, lib.NAMEq, lib.NAMEf())

            def loop(self) -> None:
                for lib in [Other()]:
                    print(lib.NAME, lib.NAMEq, lib.NAMEf())
                print([lib.NAME + lib.NAMEq for lib in [Other()]])

            def closure(self, lib: Other) -> None:
                read = lambda: lib.NAME + lib.NAMEq + lib.NAMEf()
                print(read())


        def main() -> None:
            Other().parameter(Other())
            Other().local()
            Other().loop()
            Other().closure(Other())
            print(lib.total())

        """;

    /// <summary>
    /// A parameter or a local named like the module hides it, in reads, calls and stores. By name alone
    /// <c>lib.x</c> went to the module's <c>x</c>: a wrong value for a public one, and past SPY0283 for
    /// a private one.
    /// </summary>
    [Theory]
    [InlineData("shown")]
    [InlineData("__hidden")]
    public void AnObjectNamedLikeTheModule_IsNotTheModule(string name)
    {
        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("Shadowing").WithOutputType("exe").WithEntryPoint("main.spy")
            .AddSourceFile("lib.spy", ShadowedLibrary.Replace("NAME", name, StringComparison.Ordinal))
            .AddSourceFile("main.spy", Shadowing.Replace("NAME", name, StringComparison.Ordinal), isEntryPoint: true)
            .CreateProjectFile();

        var result = helper.CompileAndExecute();

        result.Success.Should().BeTrue(string.Join("\n", result.CompilationErrors));
        result.StandardOutput.Should().Be("4 4 4\n5 5 4\n4 4 4\n[8]\n12\n14\n", "14: the module keeps its 7 and 7");
    }

    private List<CompilerDiagnostic> CompileOutside(
        string memberKind, string outsiderKind, string name, out bool success)
    {
        var member = Members.Single(m => m.Kind == memberKind);
        var outsider = Outsiders.Single(o => o.Kind == outsiderKind);
        string Fill(string text) => text.Replace("READ", member.Read, StringComparison.Ordinal)
            .Replace("NAME", name, StringComparison.Ordinal);

        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("PrivateMembers")
            .AddSourceFile("lib.spy", Fill(member.Declaration))
            .AddSourceFile("main.spy", Fill(outsider.Source))
            .CreateProjectFile();
        var result = helper.Compile();
        success = result.Success;
        return result.Diagnostics.GetErrors().ToList();
    }
}
