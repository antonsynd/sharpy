using System.Text;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// Programs whose declarations and statements break several rules at once. A variant of a valid program
/// (<see cref="ProgramVariants"/>) breaks one, so it shows that a rule reports and not which of two rules reports first;
/// a validator that asks its rules in another order gives the same record of every one of them. A program is drawn from
/// its number alone: no compiler has a say in it, except that one the parser refuses is drawn again.
/// </summary>
internal sealed class CrowdedPrograms
{
    /// <summary>
    /// Of the 549 pairs of statements in one block of <c>Semantic/Validation/</c> that both report somewhere, 389 report in
    /// one run with these programs and the wrong ones by hand; without them 82 of 496 did (counted at 025d763b8). Most of
    /// the rest exclude each other.
    /// </summary>
    internal static readonly int Count = int.Parse(System.Environment.GetEnvironmentVariable("SLV_COUNT") ?? "4000");
    private static readonly string Salt = System.Environment.GetEnvironmentVariable("SLV_SALT") ?? "";

    private const int Tries = 200;

    /// <summary>What the drawn declarations and statements refer to: one of each kind that a rule asks about.</summary>
    private const string Prelude = """
        from datetime import timedelta
        import math

        class Plain:
            x: int = 1
            __hidden: int = 2
            _guarded: int = 3
            property p: int = 4
            def m(self, a: int) -> int:
                return a
            def __secret(self) -> int:
                return 1

        class Open:
            @virtual
            def m(self, a: int) -> int:
                return a
            def sealed(self) -> int:
                return 1
            @virtual
            property get p(self) -> int:
                return 1
            property get q(self) -> int:
                return 1

        interface Shape:
            property get area(self) -> int
            def m(self, a: int) -> int
            def n(self) -> str

        class Guard:
            def __enter__(self) -> int:
                return 1
            def __exit__(self, t: object, v: object, tb: object) -> bool:
                return True

        struct Pair:
            x: int = 1
            y: int = 2

        enum Color:
            RED = 1
            BLUE = 2

        union Tree:
            case Leaf(value: int)
            case Fork(left: int, right: int)

        @dataclass(frozen=True)
        class Frozen:
            x: int = 1

        """;

    private static readonly string[] Decorators =
    [
        "abstract", "virtual", "override", "final", "static", "staticmethod", "classmethod", "readonly", "private", "protected", "public", "internal", "dataclass", "dataclass(frozen=True)",
        "dataclass(order=True, eq=False)", "dataclass(missing=1)", "deprecated", "deprecated(\"m\")", "deprecated(1)", "lru_cache", "lru_cache(maxsize=-1)", "lru_cache(1, 2)", "cache", "cache(1)", "test", "test(1)",
        "test(\"n\", tag=1)", "test.parametrize", "test.parametrize([(1,)])", "test.parametrize(1)", "test.skip", "test.skip(1)", "test.skip_if", "test.skip_if(1)", "test.fixture", "test.fixture(scope=\"s\")", "test.mark", "test.mark(1)",
        "test.collection", "test.collection(1)", "suppress", "suppress(1)", "suppress(\"SPY9999\")", "must_use", "must_use(1)", "property", "flags", "missing", "missing.deep", "System.Obsolete", "extern", "partial", "[Obsolete]", "[Obsolete([1])]", "[System.Obsolete(1 + f())]",
    ];

    private static readonly string[] Types =
        ["int", "int", "int", "str", "bool", "float", "object", "None", "list[int]", "dict[str, int]", "Iterator[int]", "int?", "Plain", "Open", "Shape", "Pair", "Color", "Tree", "tuple[int, str]", "(int) -> int", "Iterator[T]", "T", "Self", "list[int]?", "Plain?"];

    private static readonly string[] Defaults =
        ["1", "\"s\"", "None", "None()", "[]", "[1]", "{}", "{1: 2}", "(1, 2)", "1 + 2", "1.5", "True", "f()", "Plain()", "lambda: 1", "x", "a", "b", "-1", "Color.RED", "f\"{1}\"", "1 if True else 2", "math.pi", "len(\"a\")", "[v for v in [1]]", "(1 + 1)"];

    private static readonly string[] BadNames = ["badName", "BAD_NAME", "Bad", "print", "list", "len", "__under", "_under", "`class`", "`__odd`", "int", "x", "value", "str"];

    private readonly StringBuilder _text = new();
    private readonly string _seed;
    private int _drawn;
    private int _named;
    private int _depth;

    private CrowdedPrograms(string seed) => _seed = seed;

    /// <summary>The program of a number; null when no draw of it parses.</summary>
    internal static string? Program(int number)
    {
        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var source = new CrowdedPrograms($"{Salt}{number}/{attempt}").Draw();
            if (new CompilerApi().Parse(source) is { Success: true })
                return source;
        }

        return null;
    }

    private string Draw()
    {
        _text.Append(Prelude);
        for (var i = 1 + Next(3); i > 0; i--)
            Declaration(0);
        if (Chance(30))
            Line(0, Expression());
        if (Chance(70))
        {
            Line(0, "def main() -> None:");
            Body(1, inType: false);
        }

        return _text.ToString();
    }

    // ---- choices ----

    private int Next(int below) => (int)(ProgramVariants.Fnv($"{_seed}:{_drawn++}") % (uint)below);
    private bool Chance(int percent) => Next(100) < percent;
    private T Pick<T>(IReadOnlyList<T> from) => from[Next(from.Count)];
    private string Maybe(int percent, Func<string> text) => Chance(percent) ? text() : "";

    private void Line(int depth, string text)
    {
        foreach (var line in text.Split('\n'))
            _text.Append(' ', 4 * depth).Append(line).Append('\n');
    }

    private string Name(string good) => Chance(30) ? Pick(BadNames) : $"{good}{_named++}";

    private string Value() => _depth > 0 || Chance(40) ? Pick(["a", "b", "x", "o", "y", "1", "\"s\"", "None", "self", "Plain()", "Open()", "Pair()", "True", "[1]", "Color.RED"]) : Expression();

    private string Expression()
    {
        _depth++;
        try
        {
            return Next(34) switch
            {
                0 => $"{Value()}.__hidden",
                1 => $"{Value()}._guarded",
                2 => $"{Value()}.__secret()",
                3 => $"{Value()}.__eq__({Value()})",
                4 => $"{Value()}.__len__()",
                5 => $"len({Value()})",
                6 => $"{Value()}[{Value()}]",
                7 => $"{Value()} in {Value()}",
                8 => $"{Value()} {Pick(["+", "-", "*", "/", "//", "%", "**", "&", "|", "^", "<<", ">>", "@"])} {Value()}",
                9 => $"{Value()} {Pick(["<", "<=", "==", "!=", ">", ">="])} {Value()}",
                10 => $"{Value()} {Pick(["<", "in", "=="])} {Value()} {Pick(["<", "in", "=="])} {Value()}",
                11 => $"[{Pick(["v", "print", "_", "badName", "`v`"])} for {Pick(["v", "print", "badName", "`v`"])} in {Value()}]",
                12 => $"{{{Value()}: {Value()} for v in {Value()} if ({Pick(["w", "print", "v", "badName"])} := {Value()})}}",
                13 => $"({Pick(["w", "print", "badName", "a", "W"])} := {Value()})",
                14 => $"(lambda {Pick(["v", "print", "badName", "a: int = []"])}: {Value()})",
                15 => $"{Value()} ?? {Value()}",
                16 => $"{Value()} is {Pick(["None", "not None", Value()])}",
                17 => $"{Pick(["-", "+", "~", "not "])}{Value()}",
                18 => $"f({Value()}, {Pick(["n", "print", "a"])}={Value()})",
                19 => $"{Value()}.m({Value()})",
                20 => $"f\"{{{Value()}}}\"",
                21 => $"{Value()} if {Value()} else {Value()}",
                22 => $"({Value()}, {Value()})",
                23 => $"{{{Value()}: {Value()}}}",
                24 => $"[{Value()}, {Value()}]",
                25 => $"{Value()} as {Pick(Types)}",
                26 => $"print({Value()}, {Value()})",
                27 => $"(try {Value()})",
                28 => $"(maybe {Value()})",
                29 => $"super().{Pick(["__init__()", "m(1)", "missing()"])}",
                30 => $"isinstance({Value()}, {Pick(["Plain", "int", "Shape"])})",
                31 => $"{Value()}.{Pick(["x", "p", "m", "missing"])}",
                32 => $"len(\"\\U0001F600\") + {Value()}",
                _ => Value(),
            };
        }
        finally
        {
            _depth--;
        }
    }

    // ---- statements ----

    private void Body(int depth, bool inType)
    {
        for (var i = 1 + Next(depth > 2 ? 2 : 4); i > 0; i--)
            Statement(depth, inType);
    }

    private string Target() => Pick(["y", "z", "a", "print", "badName", "BAD", "self.x", "self.p", "self.new", "o.x", "o[0]", "a[0]", "`class`", "Frozen().x", "math.pi", "y, z", "self.x, a[0]", "x", "_unused", "Y"]);

    private void Statement(int depth, bool inType)
    {
        switch (Next(depth > 3 ? 16 : 31))
        {
            case 0 or 1:
                Line(depth, $"{Target()} = {Expression()}");
                break;
            case 2:
                Line(depth, $"{Name("w")}: {Pick(Types)} = {Expression()}");
                break;
            case 3:
                Line(depth, $"{Name("u")}: {Pick(Types)}");
                break;
            case 4:
                Line(depth, $"{Pick(["const", "let"])} {Name("K")}{Maybe(60, () => ": " + Pick(Types))} = {Expression()}");
                break;
            case 5:
                Line(depth, $"{Target()} {Pick(["+=", "-=", "@=", "??=", "//="])} {Expression()}");
                break;
            case 6:
                Line(depth, Pick(["return", "break", "continue", "pass", "...", "raise"]));
                break;
            case 7:
                Line(depth, $"return {Expression()}");
                break;
            case 8:
                Line(depth, $"yield {Pick(["", "from "])}{Expression()}");
                break;
            case 9:
                Line(depth, $"assert ({Value()}, \"m\")");
                break;
            case 10:
                Line(depth, $"raise {Expression()}");
                break;
            case 11:
                Line(depth, Pick(["global a", "nonlocal a", "nonlocal y", "import json", "from math import *", "from os import missing", "await a", "del a[0]"]));
                break;
            case >= 12 and <= 15:
                Line(depth, Expression());
                break;
            case 16 or 17:
                Line(depth, $"if {Expression()}:");
                Body(depth + 1, inType);
                if (Chance(50))
                {
                    Line(depth, $"elif {Expression()}:");
                    Body(depth + 1, inType);
                }

                Else(depth, inType, 60);
                break;
            case 18:
                Line(depth, $"while {Pick(["True", Expression()])}:");
                Body(depth + 1, inType);
                Else(depth, inType, 40);
                break;
            case 19 or 20:
                Line(depth, $"for {Pick(["v", "print", "badName", "y, z", "a", "self.x", "_"])} in {Expression()}:");
                Body(depth + 1, inType);
                Else(depth, inType, 40);
                break;
            case 21 or 22 or 23:
                Line(depth, "try:");
                Body(depth + 1, inType);
                for (var i = Next(4); i > 0; i--)
                {
                    Line(depth, $"except {Pick(["Exception", "ValueError", "(ValueError, KeyError)", "Exception", "SystemExit", "KeyError", "BaseException"])}{Maybe(50, () => " as " + Pick(["e", "print", "badName", "a", "`e`"]))}:");
                    Body(depth + 1, inType);
                }

                Else(depth, inType, 30);
                Line(depth, "finally:");
                Body(depth + 1, inType);
                break;
            case 24:
                Line(depth, $"with {Pick(["Guard()", "Guard()", Expression()])}{Maybe(70, () => " as " + Pick(["g", "print", "badName", "a", "`g`"]))}:");
                Body(depth + 1, inType);
                break;
            case 25 or 26:
                Line(depth, $"match {Expression()}:");
                for (var i = 1 + Next(5); i > 0; i--)
                {
                    Line(depth + 1, $"case {Pattern(2)}{Maybe(20, () => " if " + Value())}:");
                    Body(depth + 2, inType);
                }

                break;
            case 27:
                Line(depth, "defer:");
                Body(depth + 1, inType);
                break;
            default:
                Declaration(depth);
                break;
        }
    }

    private void Else(int depth, bool inType, int percent)
    {
        if (!Chance(percent))
            return;
        Line(depth, "else:");
        Body(depth + 1, inType);
    }

    private string Pattern(int depth) => Next(depth > 0 ? 13 : 8) switch
    {
        0 => "_",
        1 => Pick(["v", "print", "badName", "a", "`v`"]),
        2 => Pick(["1", "2", "\"s\"", "True", "False", "None", "1.5"]),
        3 => Pick(["Color.RED", "Color.BLUE", "Tree.Leaf", "math.pi"]),
        4 => Pick(["Plain()", "int()", "str()", "Tree.Leaf(v)", "Tree.Fork(a, b)", "Tree.Leaf(1)"]),
        5 => Pick(["> 1", "< 5", ">= \"s\""]),
        6 => "Plain(x=1)",
        7 => "{\"k\": v}",
        8 => $"{Pattern(depth - 1)} | {Pattern(depth - 1)}",
        9 => $"{Pattern(depth - 1)} as {Pick(["w", "print", "badName", "a"])}",
        10 => $"[{Pattern(depth - 1)}, {Pattern(depth - 1)}]",
        11 => $"({Pattern(depth - 1)}, {Pattern(depth - 1)})",
        _ => $"[{Pattern(depth - 1)}, *{Pick(["rest", "print"])}]",
    };

    // ---- declarations ----

    private void DecoratorsAt(int depth)
    {
        for (var i = Pick([0, 0, 1, 1, 2, 3, 5]); i > 0; i--)
            Line(depth, "@" + Pick(Decorators));
    }

    private string TypeParameters() => Maybe(25, () => "[" + Pick(["T", "T", "out T", "in T", "T: int", "T, T", "out T, in U", "T: Plain", "t", "T, print", "T: Shape"]) + "]");

    private void Declaration(int depth)
    {
        DecoratorsAt(depth);
        switch (Next(12))
        {
            case 0 or 1 or 2:
                Function(depth, inType: false);
                break;
            case 3 or 4 or 5 or 6:
                Line(depth, $"class {Name("C")}{TypeParameters()}{Maybe(55, () => $"({Pick(["Open", "Shape", "Open, Shape", "Exception", "Plain", "Shape, Shape", "ISourceGenerator", "Iterator[int]", "Frozen", "object"])})")}:");
                Members(depth + 1);
                break;
            case 7:
                Line(depth, $"struct {Name("S")}{TypeParameters()}{Maybe(30, () => $"({Pick(["Shape", "Open", "Hashable"])})")}:");
                Members(depth + 1);
                break;
            case 8:
                Line(depth, $"interface {Name("I")}{TypeParameters()}{Maybe(30, () => $"({Pick(["Shape", "Open"])})")}:");
                Members(depth + 1);
                break;
            case 9:
                Line(depth, $"enum {Name("E")}:");
                for (var i = 1 + Next(5); i > 0; i--)
                    Line(depth + 1, $"{Pick(["A", "B", "badName", "C1", "`class`", "print"])}{Maybe(80, () => " = " + Pick(["1", "2", "\"s\"", "1.5", "f()", "1 + 1", "True", "None", "-1", "x"]))}");
                break;
            case 10:
                Line(depth, $"union {Name("U")}{TypeParameters()}:");
                for (var i = 1 + Next(3); i > 0; i--)
                    Line(depth + 1, $"case {Pick(["A", "B", "badName", "C1", "print"])}({Pick(["", "v: int", "Bad: int, v: str", "v: int, v: int"])})");
                if (Chance(40))
                    Function(depth + 1, inType: true);
                break;
            default:
                Line(depth, Pick([$"type {Name("Alias")} = {Pick(Types)}", $"delegate {Name("D")}{TypeParameters()}({Parameters(inType: false)}) -> {Pick(Types)}", $"{Name("g")}: {Pick(Types)} = {Expression()}"]));
                break;
        }
    }

    private void Members(int depth)
    {
        for (var i = 1 + Next(6); i > 0; i--)
        {
            DecoratorsAt(depth);
            switch (Next(16))
            {
                case 0 or 1:
                    Line(depth, $"{Pick(["", "", "const ", "let "])}{Pick(["x", "y", "p", Name("f")])}: {Pick(Types)}{Maybe(70, () => " = " + Pick(Defaults))}");
                    break;
                case 2 or 3 or 4 or 5 or 6:
                    Function(depth, inType: true);
                    break;
                case 7 or 8 or 9 or 10:
                    Property(depth);
                    break;
                case 11 or 12:
                    var name = Pick(["changed", "Changed", "`class`", "p"]);
                    Line(depth, Pick([$"event {name}: (int) -> None", $"event add {name}(self, h: (int) -> None):\n    pass", $"event remove {name}(self, h: (int) -> None):\n    print(1)", $"event add {name}(self, h: (int) -> None): ..."]));
                    break;
                case 13 when depth < 3:
                    Declaration(depth);
                    break;
                default:
                    Statement(depth, inType: true);
                    break;
            }
        }
    }

    private void Property(int depth)
    {
        var name = Pick(["p", "p", "q", "area", "x", "P", "`p`", "badName", Name("r")]);
        var type = Pick(["int", "int", "int", "str", "T", "list[int]"]);
        switch (Next(7))
        {
            case 0:
                Line(depth, $"property {name}: {type}{Maybe(60, () => " = " + Pick(Defaults))}");
                break;
            case 1:
                Line(depth, $"property {Pick(["get", "set", "init"])} {name}: {type}{Maybe(40, () => " = " + Pick(Defaults))}");
                break;
            case 2:
                Line(depth, $"property {name}: {type} = 1\n    before_set({Pick(["new", "print", "badName"])}):\n        {Pick(["pass", "return 1", "self.p = 1"])}\n    after_set(old):\n        y = 1");
                break;
            case 3:
                var isStub = Chance(30);
                Line(depth, $"property get {name}({Parameters(inType: true)}) -> {type}:{(isStub ? " ..." : "")}");
                if (!isStub)
                    Body(depth + 1, inType: false);
                break;
            case 4 or 5:
                Line(depth, $"property set {name}({Parameters(inType: true)}){Maybe(30, () => " -> int")}:");
                Body(depth + 1, inType: false);
                break;
            default:
                Line(depth, $"property init {name}({Parameters(inType: true)}):");
                Body(depth + 1, inType: false);
                break;
        }
    }

    private string Parameters(bool inType)
    {
        var parameters = new List<string>();
        if (inType && Chance(75))
            parameters.Add("self");
        for (var i = Next(4); i > 0; i--)
        {
            parameters.Add(Pick([
                "a: int", "b: int = 1", $"{Name("p")}: {Pick(Types)}", $"{Name("p")}: {Pick(Types)} = {Pick(Defaults)}", $"{Name("p")}: {Pick(Types)} = {Pick(Defaults)}", $"b: {Pick(Types)} = {Pick(Defaults)}",
                "*args: int", "self", "a", "cls", "**kwargs: int", "*", "o: Plain?", "other: object",
            ]));
        }

        return string.Join(", ", parameters);
    }

    private void Function(int depth, bool inType)
    {
        var name = Chance(inType ? 45 : 8)
            ? Pick([
                "__init__", "__eq__", "__eq__", "__hash__", "__str__", "__bool__", "__len__", "__iter__", "__next__", "__contains__", "__getitem__", "__setitem__", "__enter__", "__exit__", "__add__", "__radd__", "__lt__", "__neg__",
                "__implicit__", "__explicit__", "__format__", "__call__", "__del__", "__new__", "__missing__", "generate",
            ])
            : Pick(["m", "n", "f", "sealed", Name("d"), Name("d")]);
        var isStub = Chance(12);
        Line(depth, $"{Maybe(8, () => "async ")}def {name}{TypeParameters()}({Parameters(inType)}){Maybe(75, () => " -> " + Pick(Types))}:{(isStub ? " ..." : "")}");
        if (!isStub)
            Body(depth + 1, inType: false);
    }
}
