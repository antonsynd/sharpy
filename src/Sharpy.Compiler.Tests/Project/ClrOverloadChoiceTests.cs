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
/// <para>#3014: with explicit type arguments every generic overload of the name with that many type
/// parameters is a candidate, whichever is declared first. Each shape therefore stands in the library
/// in both orders (<c>Two</c>/<c>Swapped</c>, <c>Results</c>/<c>ResultsSwapped</c>), and a program must
/// print the same for both.</para>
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
    public class Two
    {
        public string One<T>() => ""none "" + typeof(T).Name;
        public string One<T>(bool all) => ""bool "" + all;
        public string One<T>(string name) => ""str "" + name;
    }

    public class Swapped
    {
        public string One<T>(string name) => ""str "" + name;
        public string One<T>(bool all) => ""bool "" + all;
        public string One<T>() => ""none "" + typeof(T).Name;
    }

    // The overloads return different types and name their type parameter differently.
    public class Results
    {
        public T Get<T>() => default(T);
        public string Get<U>(U value) => ""got "" + value;
    }

    public class ResultsSwapped
    {
        public string Get<U>(U value) => ""got "" + value;
        public T Get<T>() => default(T);
    }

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

        public string Take(Node n) => ""node"";
        public string Take(string s) => ""str"";
    }

    // Overloads that differ in the number of type parameters.
    public class Counts
    {
        public string Of<A>() => ""one"";
        public string Of<A, B>() => ""two"";
        public string Of<A, B>(int n) => ""two "" + n;
    }

    public class Parent
    {
        public string Who<T>() => ""parent"";
        public string Who<T>(int n) => ""parent "" + n;
    }

    public class Child : Parent
    {
        public new string Who<T>() => ""child"";
    }

    public class Box<V>
    {
        public string Put<T>(V value) => typeof(T).Name + "" "" + value;
    }

    public class Shapes
    {
        public string Opt<T>(string s, bool b) => ""two"";
        public string Opt<T>(int n, int times = 3) => ""opt "" + n * times;
        public string Many<T>(string s) => ""one"";
        public string Many<T>(params int[] ns) => ""many "" + ns.Length;
        public string Call<T>(Func<T, int> f) => ""int"";
        public string Call<T>(Func<T, T, int> f) => ""pair"";
        public string Seq<T>(System.Collections.Generic.IEnumerable<int> xs) => ""ints"";
        public string Seq<T>(System.Collections.Generic.IEnumerable<string> xs) => ""strs"";
        public string Fn<T>(Func<T, int> f) => ""to int"";
        public string Fn<T>(Func<T, string> f) => ""to str"";
        public string Load<T>(string path) => ""load"";
        public string Load<T>(string path, Action<T> done) { done(default(T)); return ""done""; }
        public string Tie<T>(T a, object b) => ""left"";
        public string Tie<T>(object a, T b) => ""right"";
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
            "from ovl import Two, Swapped, Shapes, Results, Node\n\nclass Own:\n    pass\n\ndef main() -> None:\n"
            + $"    x = {call}\n");
        var result = helper.Compile();
        result.Success.Should().BeFalse($"`{call}` is wrong");
        var error = result.Diagnostics.GetErrors().Should().ContainSingle().Subject;
        error.Code.Should().Be(code, error.Message);
        foreach (var part in messageParts)
            error.Message.Should().Contain(part);
    }

    [Theory]
    [InlineData("Two")]
    [InlineData("Swapped")]
    public void WithTypeArguments_EveryOverloadIsReached_WhateverTheOrder(string type)
        => Prints(
            $"from ovl import {type}\n\ndef main() -> None:\n"
            + $"    t = {type}()\n"
            + "    print(t.one[int]())\n"
            + "    print(t.one[int](True))\n"
            + "    print(t.one[int](\"a\"))\n"
            + "    print(t.one[str](all=False))\n"
            + "    print(t.one[str](name=\"b\"))\n",
            "none Int32\nbool True\nstr a\nbool False\nstr b\n");

    [Theory]
    [InlineData("Results")]
    [InlineData("ResultsSwapped")]
    public void WithTypeArguments_TheCallHasTheTypeOfTheChosenOverload(string type)
        => Prints(
            $"from ovl import {type}\n\ndef main() -> None:\n"
            + $"    r = {type}()\n"
            + "    n: int = r.get[int]()\n"
            + "    s: str = r.get[int](7)\n"
            + "    print(n + 1, s.upper())\n",
            "1 GOT 7\n");

    [Fact]
    public void TheNumberOfTypeArguments_IsReadAnewAtEachCall()
        => Prints(
            "from ovl import Counts\n\ndef main() -> None:\n"
            + "    c = Counts()\n"
            + "    print(c.of[int]())\n"
            + "    print(c.of[int, str]())\n"
            + "    print(c.of[int, str](5))\n",
            "one\ntwo\ntwo 5\n");

    [Fact]
    public void AClassOfTheProgram_IsATypeArgumentLikeAnyOther()
        => Prints(
            "from ovl import Swapped, Results\n\nclass Own:\n    pass\n\ndef main() -> None:\n"
            + "    print(Swapped().one[Own]())\n"
            + "    print(Swapped().one[Own](True))\n"
            + "    print(Results().get[Own](Own()).startswith(\"got\"))\n",
            "none Own\nbool True\nTrue\n");

    [Fact]
    public void OptionalParamsAndDelegateParameters_AreReachedToo()
        => Prints(
            "from ovl import Shapes\n\ndef main() -> None:\n"
            + "    s = Shapes()\n"
            + "    print(s.opt[str](2))\n"
            + "    print(s.opt[str](2, 5))\n"
            + "    print(s.opt[str](times=4, n=2))\n"
            + "    print(s.opt[str](\"a\", True))\n"
            + "    print(s.many[str](1, 2, 3))\n"
            + "    print(s.many[str](\"a\"))\n"
            + "    print(s.call[int](lambda a, b: a + b))\n"
            + "    print(s.load[int](\"p\", lambda n: print(n + 1)))\n",
            "opt 6\nopt 10\nopt 8\ntwo\nmany 3\none\npair\n1\ndone\n");

    [Fact]
    public void AnArgumentThatTakesItsTypeFromTheParameter_IsNotReadAgainstTheFirstOverload()
        => Prints(
            "from ovl import Shapes\n\ndef main() -> None:\n"
            + "    s = Shapes()\n"
            + "    print(s.seq[int]([1]))\n"
            + "    print(s.seq[int]([\"a\"]))\n"
            + "    print(s.fn[int](lambda x: x + 1))\n"
            + "    print(s.fn[int](lambda x: str(x)))\n",
            "ints\nstrs\nto int\nto str\n");

    [Fact]
    public void AMethodThatHidesItsParentsMethod_IsTheOnlyOneOfItsShape()
        => Prints(
            "from ovl import Child\n\ndef main() -> None:\n"
            + "    print(Child().who[int]())\n"
            + "    print(Child().who[int](2))\n",
            "child\nparent 2\n");

    [Fact]
    public void TheReceiversOwnTypeArguments_AreReadAnewAtEachCall()
        => Prints(
            "from ovl import Box\n\ndef main() -> None:\n"
            + "    print(Box[int]().put[str](1))\n"
            + "    print(Box[str]().put[str](\"a\"))\n",
            "String 1\nString a\n");

    [Fact]
    public void ACallNoOverloadTakes_IsRefused()
    {
        Refuses("Results().get[Own](5)", "SPY0220", "Own", "int");
        Refuses("Two().one[int](True, True)", "SPY0224", "Two.one", "0 to 1 arguments", "got 2");
        Refuses("Two().one[int](1.5)", "SPY0220", "'bool' or 'str'", "float");
        Refuses("Swapped().one[Own](1.5)", "SPY0220", "'str' or 'bool'", "float");
        Refuses("Shapes().load[int](\"p\", lambda a, b: print(a))", "SPY0220", "(int32) -> None");
        Refuses("Two().one[int](every=True)", "SPY0234", "every");
    }

    [Fact]
    public void ACallTwoOverloadsTakeEquallyWell_IsRefusedWithBothNamed()
        => Refuses("Shapes().tie[int](1, 1)", "SPY0601", "ambiguous", "Tie(Int32, Object)", "Tie(Object, Int32)");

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
    }
}
