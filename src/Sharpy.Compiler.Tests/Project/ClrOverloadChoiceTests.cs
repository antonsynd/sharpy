using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Project;

/// <summary>
/// Which overload of a CLR method a call binds, against a hand-written C# library.
///
/// <para>#2991, #2195: a property's accessors are CLR methods too (<c>set_parent</c>), and
/// <c>SetParent</c> is spelled <c>set_parent</c> in Sharpy. C# lets nobody call an accessor by name, so it
/// is no candidate. <c>Node</c> has each property beside a method that collides with its setter.</para>
/// </summary>
public class ClrOverloadChoiceTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"sharpy_clr_overloads_{Guid.NewGuid():N}");

    public ClrOverloadChoiceTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        { Directory.Delete(_dir, recursive: true); }
        catch { /* best effort */ }
    }

    private const string LibrarySource = @"
using System;
namespace Ovl
{
    public class Node
    {
        public Node parent { get; set; }
        public void SetParent(Node p) { parent = p; }
        public void SetParent(Node p, bool keep) { parent = keep ? parent : p; }

        public bool Active { get; set; } = true;
        public void SetActive(bool value) { Active = value; }

        public string URL { get; set; } = """";
        public void SetURL(string value) { URL = ""<"" + value + "">""; }

        public static int XYZ { get; set; }
        public static int SetXYZ(int value) => XYZ = value * 2;

        public string Tag { get; set; } = """";

        [System.Runtime.CompilerServices.SpecialName]
        public string FetchTag() => ""fetched"";
        [System.Runtime.CompilerServices.SpecialName]
        public string FetchTag(int times) => ""fetched "" + times;

        public event Action Changed { add { } remove { } }

        public string Take(Node n) => ""node"";
        public string Take(string s) => ""str"";
    }
}";

    private string BuildLibrary()
    {
        var path = Path.Combine(_dir, "Ovl.dll");
        var compilation = CSharpCompilation.Create(
            "Ovl",
            new[] { CSharpSyntaxTree.ParseText(LibrarySource) },
            IntegrationTestBase.GetSharedReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var emit = compilation.Emit(path);
        emit.Success.Should().BeTrue(string.Join("\n", emit.Diagnostics));
        return path;
    }

    private ProjectCompilationHelper Project(string main)
    {
        var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("OvlUse").WithEntryPoint("main.spy").WithOutputType("exe")
            .WithAssemblyReference(BuildLibrary());
        helper.AddSourceFile("main.spy", main, isEntryPoint: true);
        helper.CreateProjectFile();
        return helper;
    }

    private void Prints(string main, string expected)
    {
        using var helper = Project(main);
        var result = helper.CompileAndExecute();
        result.Success.Should().BeTrue(string.Join("\n", result.CompilationErrors) + result.Exception);
        result.StandardOutput.Should().Be(expected);
    }

    private void Refuses(string call, string code, params string[] messageParts)
    {
        using var helper = Project(
            "from ovl import Node\n\ndef main() -> None:\n"
            + $"    x = {call}\n");
        var result = helper.Compile();
        result.Success.Should().BeFalse($"`{call}` is wrong");
        var error = result.Diagnostics.GetErrors().Should().ContainSingle().Subject;
        error.Code.Should().Be(code, error.Message);
        foreach (var part in messageParts)
            error.Message.Should().Contain(part);
    }

    [Fact]
    public void None_ReachesTheMethodBesideAPropertyOfThatName()
        => Prints(
            "from ovl import Node\n\ndef main() -> None:\n"
            + "    n = Node()\n"
            + "    n.set_parent(Node())\n"
            + "    print(n.parent is None)\n"
            + "    n.set_parent(None, True)\n"
            + "    print(n.parent is None)\n"
            + "    n.set_parent(None)\n"
            + "    print(n.parent is None)\n",
            "False\nFalse\nTrue\n");

    [Fact]
    public void AMethodSpelledLikeASetter_IsTheOneCalled()
        => Prints(
            "from ovl import Node\n\ndef main() -> None:\n"
            + "    n = Node()\n"
            + "    n.set_active(False)\n"
            + "    n.set_url(\"a\")\n"
            + "    Node.set_xyz(4)\n"
            + "    print(n.active, n.url, Node.xyz)\n",
            "False <a> 8\n");

    [Fact]
    public void None_BetweenTwoRealMethods_IsStillAmbiguous()
        => Refuses("Node().take(None)", "SPY0601", "ambiguous between 2 overloads", "Take(Node)", "Take(String)",
            "casting argument 1 to one of: Node, str");

    [Fact]
    public void AStaticMethodBesideAPropertyOfThatName_IsChecked()
        => Refuses("Node.set_xyz(\"a\")", "SPY0220", "'int32'", "'str'");

    [Fact]
    public void AnAccessorAlone_IsNoMethod()
    {
        Refuses("Node().get_tag()", "SPY0203", "get_tag");
        Refuses("Node().set_tag(\"a\")", "SPY0203", "set_tag");
        Refuses("Node().add_changed(None)", "SPY0203", "add_changed");
    }

    /// <summary>The flag that marks an accessor can stand on an ordinary method, which C# calls by name.</summary>
    [Fact]
    public void AnOrdinaryMethodMarkedSpecialName_IsCalled()
        => Prints(
            "from ovl import Node\n\ndef main() -> None:\n"
            + "    n = Node()\n"
            + "    print(n.fetch_tag(), n.fetch_tag(2))\n",
            "fetched fetched 2\n");
}
