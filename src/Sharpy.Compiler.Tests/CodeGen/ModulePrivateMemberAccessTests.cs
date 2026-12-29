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
/// <c>lib.x</c> as a value, <c>from lib import x</c>, the same with <c>as</c>}, all SPY0283, with the
/// single underscore as the control that runs.</para>
/// </summary>
public class ModulePrivateMemberAccessTests : IntegrationTestBase
{
    private readonly ITestOutputHelper _output;

    public ModulePrivateMemberAccessTests(ITestOutputHelper output) : base(output) => _output = output;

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
        ("from-import", "from lib import NAME\n\n\ndef main() -> None:\n    print(READ)\n"),
        ("from-import as", "from lib import NAME as other\n\n\ndef main() -> None:\n    print(8)\n"),
    };

    /// <summary>Every member × every way in; a generic function has no value form, private or not.</summary>
    public static IEnumerable<object[]> OutsideCells() =>
        from member in Members
        from outsider in Outsiders
        where !(member.Kind == "generic function" && outsider.Kind == "as a value")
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

    private List<CompilerDiagnostic> CompileOutside(
        string memberKind, string outsiderKind, string name, out bool success)
    {
        var member = Members.Single(m => m.Kind == memberKind);
        var outsider = Outsiders.Single(o => o.Kind == outsiderKind);
        string Fill(string text) => text.Replace("READ", member.Read, StringComparison.Ordinal)
            .Replace("NAME", name, StringComparison.Ordinal);

        using var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("PrivateMembers")
            .AddSourceFile("lib.spy", Fill(member.Declaration))
            .AddSourceFile("main.spy", Fill(outsider.Source))
            .CreateProjectFile();
        var result = helper.Compile();
        success = result.Success;
        return result.Diagnostics.GetErrors().ToList();
    }
}
