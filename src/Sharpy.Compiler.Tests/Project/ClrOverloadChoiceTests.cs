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

        [System.Runtime.CompilerServices.SpecialName]
        public string FetchTag() => ""fetched"";
        [System.Runtime.CompilerServices.SpecialName]
        public string FetchTag(int times) => ""fetched "" + times;

        public event Action Changed { add { } remove { } }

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

    public class Item { public int num { get; set; } = 4; public string name = ""item""; }

    // What C# tells apart by its finer rules.
    public class Finer
    {
        public string Sub<T>(Action<T> f) where T : new() { f(new T()); return ""act T""; }
        public string Sub<T>(Action f) { f(); return ""act""; }
        public string Pick<T>(Func<T, int> f) where T : new() => ""int "" + f(new T());
        public string Pick<T>(Func<T, string> f) where T : new() => ""str "" + f(new T());
        public string Gen<T>(T a) => ""T"";
        public string Gen<T>(int a) => ""int"";
        public string Nest<T>(System.Collections.Generic.List<T> a) => ""T"";
        public string Nest<T>(System.Collections.Generic.List<int> a) => ""int"";
        public string Each<T>(System.Collections.Generic.IEnumerable<T> xs) => ""enum"";
        public string Each<T>(string s) => ""str"";
        public string Put<T>(T v) => v == null ? ""null"" : ""val"";
        public string Put<T>(T v, int n) => ""two"";
    }

    public class Below
    {
        public string Who<T>(int n) => ""below"";
        public virtual string Over<T>(int n) => ""int"";
    }

    public class Above : Below
    {
        public int Who<T>(object n) => 7;
        public override string Over<T>(int n) => ""over"";
        public string Over<T>(string s) => ""str"";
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

    // Overloads whose results have different types, so that a wrong choice gives a wrong value.
    public class Open
    {
        public int Lo<T>(object o) => 5;
        public double Lo<T>(System.Collections.Generic.IEnumerable<T> xs) => 5;
        public string On<T>(T a, object b) => ""object"";
        public string On<T>(T a, T b) => ""T"";
        public int Arr<T>(object o) => 5;
        public double Arr<T>(T[] xs) => 5;
        public int By<T>(object o) => 5;
        public double By<T>(System.Collections.Generic.IComparer<T> c) => 5;
        public int Two<K, V>(object o) => 5;
        public double Two<K, V>(System.Collections.Generic.IEnumerable<K> xs) => 5;
        public int Wrap<T>(object o) => 5;
        public double Wrap<T>(Wrapped<T> w) => 5;
        public int Some<T>(object o) => 5;
        public double Some<T>(params T[] xs) => 5;
    }

    // The same trap for arguments that C# certainly refuses: the overload for `object` gives an int.
    public class Refusing
    {
        public int List<T>(object o) => 5;
        public double List<T>(System.Collections.Generic.List<T> x) => 5;
        public int Items<T>(object o) => 5;
        public double Items<T>(System.Collections.Generic.IList<T> x) => 5;
        public int Act<T>(object o) => 5;
        public double Act<T>(Action<T> f) => 5;
        public int Kind<T>(object o) => 5;
        public double Kind<T>(Type t) => 5;
        public int Span<T>(object o) => 5;
        public double Span<T>(ReadOnlySpan<T> t) => 5;
        public int Pairs<T>(object o) => 5;
        public double Pairs<T>(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, T>> x) => 5;
        public int Plain<T>(object o) => 5;
        public double Plain<T>(System.Collections.IEnumerable x) => 5;
        public int Test<T>(object a, T b = default) => 5;
        public double Test<T>(Predicate<T> f) => 5;
        public int Run<T>(object o) => 5;
        public double Run<T>(Action f) => 5;
        public string Out<T>(out int x) { x = 1; return ""s""; }
        public int Out<T>(out string x) { x = ""o""; return 5; }
    }

    public class Numbers
    {
        public int Small<T>(byte x) => 5;
        public double Small<T>(double x) => 5;
        public int Maybe<T>(IComparable<T> a) => 5;
        public double Maybe<T>(int? a) => 5;
        public static int Fixed(byte x) => 5;
        public static double Fixed(double x) => 5;
        public int Two<T>(T a, object b) => 5;
        public double Two<T>(object a, T b, int n = 0) => 5;
    }

    public class NumbersBase
    {
        public int Wide<T>(double x) => 5;
    }

    public class NumbersDerived : NumbersBase
    {
        public double Wide<T>(float x) => 5;
    }

    public class Wrapped<T>
    {
        public static implicit operator Wrapped<T>(string s) => new Wrapped<T>();
    }

    public class AnyOrder : System.Collections.Generic.IComparer<object>
    {
        public int Compare(object a, object b) => 0;
    }

    public class Tails
    {
        public double Pa<T>(params int[] ns) => ns.Length;
        public int Pa<T>(int first, params int[] ns) => ns.Length;
        public static double Plain(params int[] ns) => ns.Length;
        public static int Plain(int first, params int[] ns) => ns.Length;
        public double Empty<T>(int a, params int[] ns) => 5;
        public int Empty<T>(int a, int b = 0, int c = 0) => 5;
        public static double Bare(int a, params int[] ns) => 5;
        public static int Bare(int a, int b = 0, int c = 0) => 5;
        public static int Rest(int a, params int[] b) => 5;
        public static double Rest(int a, int b = 0, params int[] c) => 5;
        public double Name<T>(IComparable<T> a) => 5;
        public int Name<T>(params int[] a) => 5;
    }

    public class Hidden
    {
        public double Go<T>(Action<T> f) => 7;
        public double Find<T>(string s, out int n) { n = 1; return 7; }
    }

    // Another overload comes first, so that the hiding one is not chosen for being the first declared.
    public class Hiding : Hidden
    {
        public string Go<U>(int first) => ""first"";
        public new int Go<U>(Action<U> f) => 7;
        public string Find<U>(int first) => ""first"";
        public new int Find<U>(string s, out int n) { n = 2; return 7; }
    }

    public class Specific
    {
        public string Act<T>(Action<T> f) => ""T"";
        public string Act<T>(Action<int> f) => ""int"";
        public string Map<T>(System.Collections.Generic.Dictionary<T, int> d) => ""T, int"";
        public string Map<T>(System.Collections.Generic.Dictionary<T, T> d) => ""T, T"";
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
            "from ovl import Two, Swapped, Shapes, Results, Node, Finer, Open\n\nclass Own:\n    pass\n\ndef main() -> None:\n"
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
            + "    names = [\"a\"]\n"
            + "    print(s.seq[int](names))\n"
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
    public void ALambdasParameters_HaveTypes_SoThatItsArithmeticIsPythons()
        => Prints(
            "from ovl import Finer, Item\n\nclass Own:\n    n: int = 5\n\ndef main() -> None:\n"
            + "    f = Finer()\n"
            + "    print(f.sub[Item](lambda x: print((x.num + 1) / 2, (x.num - 9) // 2, x.num ** 2)))\n"
            + "    print(f.sub[Item](lambda: print(1)))\n"
            + "    print(f.sub[Own](lambda x: print(x.n / 2)))\n"
            + "    print(f.pick[Item](lambda x: (x.num - 9) // 2))\n"
            + "    print(f.pick[Item](lambda x: x.name))\n"
            + "    print(f.pick[Item](lambda x: str(x.num / 8)))\n",
            "2.5 -3 16\nact T\n1\nact\n2.5\nact T\nint -3\nstr item\nstr 0.5\n");

    [Fact]
    public void OfTwoOverloadsMadeEqual_TheMoreSpecificDeclarationWins()
        => Prints(
            "from ovl import Finer\nfrom system.collections.generic import List\n\ndef main() -> None:\n"
            + "    print(Finer().gen[int](1), Finer().gen[str](\"a\"), Finer().nest[int](List[int]()))\n",
            "int T int\n");

    [Fact]
    public void AMethodOfTheDerivedClass_ComesBeforeABetterOneOfItsBase()
        => Prints(
            "from ovl import Above\n\ndef main() -> None:\n"
            + "    print(Above().who[int](1) + 1)\n"
            + "    print(Above().over[int](1), Above().over[int](\"a\"))\n",
            "8\nover str\n");

    [Fact]
    public void AnEmptyList_TakesItsTypeFromTheOverloadThatTakesAList()
        => Prints(
            "from ovl import Finer\n\ndef main() -> None:\n"
            + "    print(Finer().each[int]([]), Finer().each[int]([1]), Finer().each[int](\"a\"))\n",
            "enum enum str\n");

    /// <summary>
    /// A class of the program has no CLR type, so it leaves the overloads open. What is certain about them all
    /// the same is asked before the choice: <c>"a"</c> is no <c>Own</c>, and a <c>str</c> no sequence of them.
    /// </summary>
    [Fact]
    public void AnOpenFormalThatCannotTakeTheArgument_IsNotChosen()
        => Prints(
            "from ovl import Open, AnyOrder, Wrapped\n\nclass Own:\n    pass\n\nclass Less(Own):\n    pass\n\ndef main() -> None:\n"
            + "    o = Open()\n"
            + "    print(o.lo[Own](\"a\") / 2, o.lo[Own]([Own()]) / 2, o.lo[Own](3) / 2)\n"
            + "    print(o.lo[Own](\"a\") + 1, o.lo[Own]([Own()]) + 1)\n"
            + "    print(o.on[Own](Own(), \"a\"), o.on[Own](Own(), Own()), o.on[Own](Own(), Less()))\n"
            + "    print(o.arr[Own](\"a\") + 1, o.arr[Own]([1]) + 1)\n"
            + "    print(o.by[Own](\"a\") + 1, o.by[Own](AnyOrder()) + 1)\n"
            + "    print(o.two[int, Own]([1]) + 1, o.two[Own, int]([1]) + 1)\n"
            + "    print(o.wrap[Own](5) + 1, o.wrap[Own](Wrapped[Own]()) + 1)\n"
            + "    print(o.some[Own](\"a\") + 1, o.some[Own](Own(), Own()) + 1)\n",
            "2.5 2.5 2.5\n6 6.0\nobject T T\n6 6\n6 6.0\n6.0 6\n6 6.0\n6 6.0\n");

    /// <summary>
    /// What C# certainly refuses is no candidate, whether the ARGUMENT is of a class of the program, or the
    /// type argument is a type whose CLR type does not say the same (<c>list[int]</c>, <c>Version</c>), or
    /// everything is plain. Halved: a wrong choice prints 2.
    /// </summary>
    [Theory]
    [InlineData("Refusing().list[Own](Own())")]
    [InlineData("Refusing().list[Own](Less())")]
    [InlineData("Refusing().items[Own]([Less()])")]
    [InlineData("Refusing().act[Own](Own())")]
    [InlineData("Open().lo[Own](Own())")]
    [InlineData("Open().lo[list[int]](\"a\")")]
    [InlineData("Open().lo[list[Own]](\"a\")")]
    [InlineData("Open().lo[Version](\"a\")")]
    [InlineData("Open().lo[DayOfWeek](\"a\")")]
    [InlineData("Open().two[int, Own]([\"x\"])")]
    [InlineData("Open().arr[int]([1])")]
    [InlineData("Refusing().kind[int](\"a\")")]
    [InlineData("Refusing().span[int](1)")]
    [InlineData("Refusing().pairs[Own]([Less()])")]
    [InlineData("Refusing().plain[int](show)")]
    [InlineData("Refusing().act[int](inc)")]
    [InlineData("Refusing().test[int](inc)")]
    [InlineData("Refusing().run[int](lambda: 1)")]
    [InlineData("Refusing().out[int](out s: str)")]
    [InlineData("Numbers().small[int](1)")]
    [InlineData("Numbers().small[int](300)")]
    [InlineData("Numbers.fixed(1)")]
    [InlineData("Numbers().two[int](1, 1)")]
    [InlineData("NumbersDerived().wide[int](1.5)")]
    [InlineData("Tails.rest(1)")]
    [InlineData("Tails.rest(1, 2)")]
    [InlineData("Tails().name[int](a=1)")]
    public void AnOverloadCSharpRefuses_IsNotChosen(string call)
        => Prints(
            "from ovl import Open, Refusing, Numbers, NumbersDerived, Tails\nfrom system import Version, DayOfWeek\n\n"
            + "class Own:\n    pass\n\nclass Less(Own):\n    pass\n\n"
            + "def show(n: int) -> None:\n    print(n)\n\ndef inc(n: int) -> int:\n    return n + 1\n\n"
            + $"def main() -> None:\n    print({call} / 2)\n",
            "2.5\n");

    /// <summary>Only Sharpy reads <c>1.5</c> as a <c>float32</c>, so the derived class has no method for it.</summary>
    [Fact]
    public void ADerivedMethodOnlySharpyWouldCall_DoesNotHideTheBase()
        => Prints(
            "from ovl import NumbersDerived\n\ndef main() -> None:\n    r: int = NumbersDerived().wide[int](1.5)\n    print(r)\n",
            "5\n");

    /// <summary>And what C# takes is still chosen, by variance, by a base class, by an operator.</summary>
    [Theory]
    [InlineData("Open().lo[Own]([Less()])")]
    [InlineData("Open().lo[list[int]]([[1]])")]
    [InlineData("Open().lo[object]([\"a\"])")]
    [InlineData("Open().wrap[Own](\"a\")")]
    [InlineData("Refusing().items[Own]([Own()])")]
    [InlineData("Refusing().act[int](show)")]
    [InlineData("Refusing().act[Own](lambda x: print(x))")]
    [InlineData("Refusing().pairs[Own]({\"a\": Own()})")]
    [InlineData("Refusing().plain[int]([1])")]
    [InlineData("Refusing().plain[Own](\"a\")")]
    [InlineData("Refusing().test[int](lambda n: n > 1)")]
    [InlineData("Refusing().run[int](lambda: print(1))")]
    [InlineData("Numbers().maybe[int](1)")]
    public void AnOverloadCSharpPrefers_IsChosen(string call)
    {
        const string Program = "from ovl import Open, Refusing, Numbers\n\nclass Own:\n    pass\n\nclass Less(Own):\n    pass\n\n"
            + "def show(n: int) -> None:\n    print(n)\n\ndef main() -> None:\n";

        Prints(Program + $"    r: float = {call}\n    print(r / 2)\n", "2.5\n");

        // C# binds the right overload whatever the checker thinks; that an int refuses the result shows the choice.
        using var helper = Project(Program + $"    r: int = {call}\n    print(r)\n");
        var error = helper.Compile().Diagnostics.GetErrors().Should().ContainSingle().Subject;
        error.Code.Should().Be("SPY0220", error.Message);
        error.Message.Should().Contain("float64").And.Contain("int32");
    }

    /// <summary>Of two methods that both spread their <c>params</c> tail, C# prefers the one with more declared
    /// parameters; one that needs no tail comes before both. The rule is shared with static calls
    /// without type arguments. Divided, because C# binds the right method whatever the checker thinks: only a result that is
    /// used as an <c>int</c> or a <c>float</c> shows which one the checker chose.</summary>
    [Fact]
    public void OfTwoParamsMethods_TheOneWithMoreDeclaredParametersWins()
        => Prints(
            "from ovl import Tails\n\ndef main() -> None:\n"
            + "    t = Tails()\n"
            + "    print(t.pa[str](5, 6) / 2, Tails.plain(5, 6) / 2, t.pa[str](5) / 2, Tails.plain(5) / 2)\n"
            + "    print(t.empty[str](1) / 2, Tails.bare(1) / 2, t.empty[str](1, 2, 3, 4) / 2, Tails.bare(1, 2, 3, 4) / 2)\n",
            "0.5 0.5 0.0 0.0\n2.5 2.5 2.5 2.5\n");

    /// <summary>A <c>new</c> method hides its base's of the same shape, whatever its parameters are and
    /// whatever its type parameter is called.</summary>
    [Fact]
    public void AHiddenMethod_IsNoCandidate()
        => Prints(
            "from ovl import Hiding\n\nclass Own:\n    pass\n\ndef show(n: int) -> None:\n    print(n)\n\ndef main() -> None:\n"
            + "    h = Hiding()\n"
            + "    print(h.go[int](show) / 2, h.go[int](lambda n: print(n)) / 2, h.go[Own](lambda n: print(1)) / 2)\n"
            + "    print(h.find[int](\"a\", out n: auto) / 2, n, h.go[int](3))\n",
            "3.5 3.5 3.5\n3.5 2 first\n");

    [Fact]
    public void TheMoreSpecificDeclaration_IsReadFromTheClrTypes()
        => Prints(
            "from ovl import Specific\nfrom system.collections.generic import Dictionary\n\ndef main() -> None:\n"
            + "    s = Specific()\n"
            + "    print(s.act[int](lambda n: print(n)), s.map[int](Dictionary[int, int]()))\n",
            "int T, int\n");

    [Fact]
    public void None_IntoATypeParameterClosedAsNonNullable_IsRefused()
        => Refuses("Finer().put[str](None)", "SPY0229", "None", "str");

    [Fact]
    public void ACallNoOverloadTakes_IsRefused()
    {
        Refuses("Results().get[Own](5)", "SPY0220", "Own", "int");
        Refuses("Two().one[int](True, True)", "SPY0354", "Two.one", "0 to 1 arguments", "got 2");
        Refuses("Two().one[int](1.5)", "SPY0220", "'bool' or 'str'", "float");
        Refuses("Swapped().one[Own](1.5)", "SPY0220", "'str' or 'bool'", "float");
        Refuses("Shapes().load[int](\"p\", lambda a, b: print(a))", "SPY0220", "(int32) -> None");
        Refuses("Two().one[int](every=True)", "SPY0234", "every");
        Refuses("Open().on[Own](1, Own())", "SPY0220", "Own", "int");
        Refuses("Two().one[int](lambda x: x)", "SPY0220", "<?>");
    }

    [Fact]
    public void ACallTwoOverloadsTakeEquallyWell_IsRefusedWithBothNamed()
    {
        Refuses("Shapes().tie[int](1, 1)", "SPY0601", "ambiguous", "Tie(Int32, Object)", "Tie(Object, Int32)");
        Refuses("Shapes().tie[Own](Own(), Own())", "SPY0601", "ambiguous", "Tie(T, Object)", "Tie(Object, T)");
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
