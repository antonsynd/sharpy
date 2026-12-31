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

    // Every method returns 5; whether `/ 2` gives 2.5 or 2 shows which return type the checker assumed.
    public class Counts
    {
        public double Longer<T>(bool a) => 5;
        public int Longer<T>() => 5;
        public double Shorter<T>() => 5;
        public int Shorter<T>(bool a) => 5;
        public double Tail<T>() => 5;
        public double Tail<T>(object a, object b) => 5;
        public int Tail<T>(params int[] rest) => 5;
        public double Extra<T>() => 5;
        public double Extra<T>(object o) => 5;
        public int Extra<T>(int n, int k = 1) => 5;
        public double Listed<T>() => 5;
        public double Listed<T>(object a, object b) => 5;
        public int Listed<T>(params System.Collections.Generic.IEnumerable<int> rest) => 5;
        public int Same<T>(string s) => 5;
        public double Same<T>(int n) => 5;
        public double Several<T>() => 5;
        public int Several<T>(string s) => 5;
        public int Several<T>(int n) => 5;
        public string Of<T>() => typeof(T).Name;
        public string Of<T, U>(bool a) => ""both"";
        public string Of<T, U>() => typeof(T).Name + typeof(U).Name;
    }

    public class Put<V>
    {
        public int Stash<T>(V v) => 5;
        public double Stash<T>(V v, V w) => 5;
    }

    public class Kept<V>
    {
        public V Give<T>() => default;
        public V Give<T>(V v) => v;
    }

    public class Bag : System.Collections.Generic.List<int>
    {
        public double Count<T>(int a, int b) => 5;
        public double Count<T>() where T : class => 5;
    }

    public interface IBase { int Get<T>(int n); }
    public interface IDerived : IBase { double Get<T>(); double Get<T>(IDisposable d); }
    public class Derived : IDerived
    {
        public int Get<T>(int n) => 5;
        public double Get<T>() => 5;
        public double Get<T>(IDisposable d) => 5;
    }

    public class HandlerBase { public double Handle<T>(Func<T, int> f, string s) => 5; }
    public class Handler : HandlerBase { public int Handle<T>(Func<T, int> f, object s) => 5; }

    public class Box<V>
    {
        public int Use<T>(V v) => 5;
        public double Use<T>(object o) => 5;
    }

    public class Loose
    {
        public int Put<T>(object a) => 5;
        public double Put<T>(IDisposable a) => 5;
        public int Read<T>(object a) => 5;
        public double Read<T>(in string a) => 5;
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

    /// <summary>
    /// With written type arguments the first declared overload was the only one (#3014). Now the number of
    /// arguments chooses, in whichever order the library declares them.
    /// </summary>
    [Theory]
    [InlineData("Counts().longer[int]()")]
    [InlineData("(Counts().longer[int])()")]
    [InlineData("Counts().shorter[int](True)")]
    [InlineData("Counts().shorter[int](a=True)")]
    public void TheOnlyOverloadThatTakesSoManyArguments_IsCalled(string call)
        => Prints($"from ovl import Counts\n\ndef main() -> None:\n    print({call} / 2)\n", "2.5\n");

    [Fact]
    public void TheFirstOverload_IsStillCalled()
        => Prints(
            "from ovl import Counts\n\ndef main() -> None:\n"
            + "    a: float = Counts().longer[int](True)\n    b: float = Counts().shorter[int]()\n    print(a / 2, b / 2)\n",
            "2.5 2.5\n");

    /// <summary>The number of type arguments used to be forgotten between two calls.</summary>
    [Fact]
    public void OneCall_DoesNotDecideTheNext()
        => Prints(
            "from ovl import Counts\n\ndef main() -> None:\n"
            + "    print(Counts().of[int](), Counts().of[int, str](), Counts().of[int, str](True))\n"
            + "    print(Counts().longer[int]() / 2, Counts().longer[int](True) / 2)\n",
            "Int32 Int32String both\n2.5 2.5\n");

    /// <summary>
    /// Runs because the second call gets the signature of the first: a class of the program has no CLR type,
    /// and <c>list[Own]</c> becomes <c>List&lt;object&gt;</c>, which the argument would not fit.
    /// </summary>
    [Fact]
    public void AReceiverOverAListOfAProgramClass_IsStillCalled()
        => Prints(
            "from ovl import Put\n\nclass Own:\n    pass\n\ndef main() -> None:\n    xs: list[Own] = [Own()]\n"
            + "    print(Put[Own]().stash[str](Own()) / 2, Put[list[Own]]().stash[str](xs) / 2)\n",
            "2.5 2.5\n");

    /// <summary>`list[Own]` once more, with a spread, which has no count.</summary>
    [Theory]
    [InlineData("Put[Own]().stash[str](*(Own(),))", "Put[list[Own]]().stash[str](xs)")]
    [InlineData("Put[Own]().stash[str](Own())", "Put[list[Own]]().stash[str](*(xs,))")]
    public void ASpread_SharesTheSignature(string one, string two)
        => Prints(
            "from ovl import Put\n\nclass Own:\n    pass\n\ndef main() -> None:\n    xs: list[Own] = [Own()]\n"
            + $"    print({one} / 2, {two} / 2)\n",
            "2.5 2.5\n");

    /// <summary>An overload chosen by the count has the signature of its own receiver.</summary>
    [Theory]
    [InlineData("float", "1.5", "int", "5", "0.75 2.5")]
    [InlineData("int", "5", "float", "1.5", "2.5 0.75")]
    public void EachReceiver_HasItsOwnSignature(string v1, string a1, string v2, string a2, string printed)
        => Prints(
            "from ovl import Kept\n\ndef main() -> None:\n"
            + $"    print(Kept[{v1}]().give[str]({a1}) / 2, Kept[{v2}]().give[str]({a2}) / 2)\n",
            printed + "\n");

    /// <summary>Overloads that differ in types only are left to the first one, as before.</summary>
    [Theory]
    [InlineData("Counts().same[int](1)", "SPY0220")]
    [InlineData("Counts().several[int](1)", "SPY0354")]
    [InlineData("Counts().of[int](True)", "SPY0354")]
    [InlineData("Counts().tail[int](1, 2)", "SPY0354")]
    [InlineData("Counts().extra[int](1)", "SPY0354")]
    [InlineData("Counts().listed[int](1, 2)", "SPY0354")]
    [InlineData("Seen().get[int](1)", "SPY0354")]
    [InlineData("Bag().count[int]()", "SPY0354")]
    [InlineData("Counts().longer[int](True, True)", "SPY0354")]
    [InlineData("Counts().shorter[int](*[1, 2])", "SPY0354")]
    public void WhatTheCountDoesNotDecide_StaysRefused(string call, string code)
    {
        using var helper = Project(
            "from ovl import Counts, Bag, IDerived, Derived\n\ndef Seen() -> IDerived:\n    return Derived()\n\n"
            + $"def main() -> None:\n    x = {call}\n");
        helper.Compile().Diagnostics.GetErrors().Should().ContainSingle().Which.Code.Should().Be(code);
    }

    /// <summary>
    /// Calls for which the first overload is also C#'s choice. An attempt to choose by type (#3023) typed
    /// them by another one, or refused them.
    /// </summary>
    [Theory]
    [InlineData("Loose().put[int](thing)")]
    [InlineData("Loose().put[int](Hue.RED)")]
    [InlineData("Loose().read[int](5)")]
    [InlineData("Handler().handle[int](lambda x: x + 1, \"x\")")]
    [InlineData("Box[Own]().use[int](Own())")]
    public void OverloadsWithTheSameCount_KeepTheFirst(string call)
        => Prints(
            "from ovl import Loose, Handler, Box\n\nclass Own:\n    pass\n\nenum Hue:\n    RED = 1\n    BLUE = 2\n\n"
            + $"def main() -> None:\n    thing: object = 1\n    print({call} / 2)\n",
            "2.5\n");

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
