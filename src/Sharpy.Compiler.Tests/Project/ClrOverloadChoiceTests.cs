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

    public class Odd
    {
        public double Scoop<T>(int self, int n) => 5;
        public double Scoop<T>(int self) => 5;
        public double Bound<T>(int n) => 5;
        public double Bound<T>() where T : class => 5;
        public double Based<T>(int n) => 5;
        public double Based<T>() where T : IDisposable => 5;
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
        public double Count<T>(IDisposable d) => 5;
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

    private string BuildLibrary() => Compile(Path.Combine(_dir, "Ovl.dll"), LibrarySource);

    private static string Compile(string path, string source, params Microsoft.CodeAnalysis.MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(path),
            new[] { CSharpSyntaxTree.ParseText(source) },
            IntegrationTestBase.GetSharedReferences().Concat(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var emit = compilation.Emit(path);
        emit.Success.Should().BeTrue(string.Join("\n", emit.Diagnostics));
        return path;
    }

    private ProjectCompilationHelper Project(string main, string? library = null)
    {
        var helper = new ProjectCompilationHelper(_output);
        helper.WithRootNamespace("OvlUse").WithEntryPoint("main.spy").WithOutputType("exe")
            .WithAssemblyReference(library ?? BuildLibrary());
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

    /// <summary>The arity check leaves out a parameter called <c>self</c>, so this fits the first overload.</summary>
    [Fact]
    public void AParameterCalledSelf_IsNotCounted()
        => Prints("from ovl import Odd\n\ndef main() -> None:\n    print(Odd().scoop[int](1) / 2)\n", "2.5\n");

    /// <summary>
    /// An overload, or an attribute on it, cannot be read without the other library. Once the library is in the
    /// discovery cache it loads without that one.
    /// </summary>
    [Theory]
    [InlineData("tone[int]()")]
    [InlineData("mark[int](1)")]
    public void AnOverloadOverAMissingLibrary_LeavesTheFirst(string call)
    {
        var gone = Path.Combine(_dir, "Gone.dll");
        var holey = Path.Combine(_dir, "Holey.dll");
        var alone = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "alone")).FullName, "Holey.dll");
        Compile(gone, "namespace Gone { public class Options { } public enum Level { Low, High } }");
        Compile(holey,
            "namespace Holey { public class Half { public double Tone<T>() => 5; public double Tone<T>(int n, Gone.Options o) => 5;"
            + " public double Mark<T>([System.ComponentModel.DefaultValue(Gone.Level.High)] int n) => 5; } }",
            Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(gone));

        File.Copy(holey, alone);

        foreach (var library in new[] { holey, alone })
        {
            using var helper = Project($"from holey import Half\n\ndef main() -> None:\n    print(Half().{call} / 2)\n", library);
            var result = helper.CompileAndExecute();
            result.Success.Should().BeTrue($"{library}\n" + string.Join("\n", result.CompilationErrors) + result.Exception);
            result.StandardOutput.Should().Be("2.5\n");
        }
    }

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
    /// and <c>list[Own]</c> becomes <c>List&lt;object&gt;</c>, which the argument would not fit. A spread has no
    /// count and shares that signature.
    /// </summary>
    [Theory]
    [InlineData("Put[Own]().stash[str](Own())", "Put[list[Own]]().stash[str](xs)")]
    [InlineData("Put[Own]().stash[str](*(Own(),))", "Put[list[Own]]().stash[str](xs)")]
    [InlineData("Put[Own]().stash[str](Own())", "Put[list[Own]]().stash[str](*(xs,))")]
    public void AReceiverOverAListOfAProgramClass_IsStillCalled(string one, string two)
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
    [InlineData("Bag().count[int](lambda x: x > 1)", "SPY0354")] // C# goes on to Enumerable.Count, an int
    [InlineData("Counts().longer[int](True, True)", "SPY0354")]
    [InlineData("Counts().shorter[int](*[1, 2])", "SPY0354")]
    [InlineData("Odd().bound[int]()", "SPY0354")]
    [InlineData("Odd().based[int]()", "SPY0354")]
    public void WhatTheCountDoesNotDecide_StaysRefused(string call, string code)
    {
        using var helper = Project(
            "from ovl import Counts, Bag, Odd, IDerived, Derived\n\ndef Seen() -> IDerived:\n    return Derived()\n\n"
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
