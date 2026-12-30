using System.Text;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Properties.Differential;

/// <summary>
/// <c>a ?? b</c> evaluates <c>a</c> once, and <c>b</c> once and only when <c>a</c> is absent, whether the left
/// side is a <c>T?</c> or a <c>T | None</c> (#3016: on a <c>T?</c> the right side always ran). The two spellings
/// are each other's twin: the full product of payload, left shape, right shape, position and presence is
/// printed as one program per spelling. The programs must print the same, and each cell's trace is
/// checked against the rule itself, so two spellings that are wrong alike are red too.
/// <para><b>No twin</b> for a number whose right side hoists: on an <c>int | None</c> that is SPY0908 (CS0266,
/// the hoisting route stores the <c>int?</c> into an <c>int</c>). The <c>int?</c> side of those cells is
/// still held to the rule.</para>
/// </summary>
public class OptionalCoalesceDifferentialTests : IntegrationTestBase
{
    public OptionalCoalesceDifferentialTests(ITestOutputHelper output) : base(output)
    {
        // Two programs of several hundred cells each: the compile path's log alone passes the ceiling (#2438).
        MuteCompilePath = true;
    }

    private sealed record Payload(string Name, string Type, string Present, string Fallback);

    /// <summary>A right side; <c>{0}</c> is the payload's name. <c>AbsentTrace</c> is what it prints when it runs.</summary>
    private sealed record Right(string Text, params string[] AbsentTrace)
    {
        public bool Hoists { get; init; }
    }

    /// <summary>Statements around the expression <c>{0}</c>, which they evaluate <c>Times</c> times; <c>{1}</c> is
    /// the payload's type and <c>{2}</c> its fallback value.</summary>
    private sealed record Position(string Text, int Times = 1);

    private static readonly Payload[] Payloads =
    {
        new("num", "int", "1", "2"),
        new("text", "str", "\"one\"", "\"two\""),
        new("many", "list[int]", "[1]", "[2]"),
    };

    /// <summary>The left side, and whether it traces itself. <c>{0}</c> is the payload's name.</summary>
    private static readonly (string Text, bool Traced)[] Lefts =
    {
        ("p", false),
        ("left_{0}(p)", true),
        ("Box_{0}(p).v", false),
    };

    private static readonly Right[] Rights =
    {
        new("right_{0}()", "right"),
        new("middle_{0}() ?? right_{0}()", "middle", "right"),
        // Hoists statements: the emitter's other route.
        new("only_{0}([right_{0}() for z in range(1)])", "right") { Hoists = true },
        new("fail_{0}()", "fail"),
    };

    private static readonly Position[] Positions =
    {
        new("print({0})"),
        new("v: {1} = {0}\n        print(v)"),
        new("print(f\"{{{0}}}\")"),
        new("print(({0}) == {2})"),
        new("if ({0}) == {2}:\n            print(\"same\")"),
        new("f: () -> {1} = lambda: {0}\n        print(f())"),
        new("print([{0} for y in range(2)])", 2),
        new("print([y for y in range(2) if ({0}) == {2}])", 2),
    };

    [Fact]
    public void RightSide_RunsOnlyWhenTheLeftIsAbsent_OnBothSpellings()
    {
        var cells = Cells().ToList();
        var twins = cells.Where(cell => cell.HasTwin).ToList();
        var optional = Run(BuildProgram(cells, t => t + "?", v => $"Some({v})", "None()"));
        var nullable = Run(BuildProgram(twins, t => t + " | None", v => v, "None"));

        Assert.Equal(Payloads.Length * Lefts.Length * Rights.Length * Positions.Length * 2, optional.Count);
        Assert.Equal(optional.Count - Lefts.Length * Positions.Length * 2, nullable.Count);
        Assert.All(cells, cell => Assert.Equal((cell.Id, cell.Trace), (cell.Id, TraceOf(optional[cell.Id]))));
        Assert.All(twins, cell => Assert.Equal((cell.Id, nullable[cell.Id]), (cell.Id, optional[cell.Id])));
    }

    /// <summary>
    /// The hosts that place the expression somewhere the generated positions do not: a type parameter's
    /// payload, a base-constructor argument, a field initializer, a loop condition (evaluated again for every
    /// test), a match guard and a statement whose value is dropped.
    /// </summary>
    [Fact]
    public void RightSide_RunsOnlyWhenTheLeftIsAbsent_InOtherHosts()
    {
        var printed = Run("""
            class Base:
                size: int

                def __init__(self, size: int):
                    self.size = size

            class Derived(Base):
                def __init__(self, size: int?):
                    super().__init__(size ?? right())

            module_left: int? = Some(1)

            class Field:
                v: int = module_left ?? right()

            def left(v: int?) -> int?:
                print(">left")
                return v

            def right() -> int:
                print(">right")
                return 2

            def generic[T](a: T?, b: () -> T) -> T:
                return a ?? b()

            def guard(o: int?, n: int) -> str:
                match n:
                    case 1 if (left(o) ?? right()) == 1:
                        return "one"
                    case _:
                        return "other"

            def count(o: int?) -> int:
                n = 0
                while n < (left(o) ?? right()):
                    n += 1
                return n

            def bare(o: int?) -> None:
                left(o) ?? right()

            def main():
                print("#generic_present")
                print(generic(Some(1), right))
                print("#generic_absent")
                print(generic(None(), right))
                print("#generic_text")
                print(generic(Some("one"), lambda: "two"))
                print("#base_present")
                print(Derived(Some(1)).size)
                print("#base_absent")
                print(Derived(None()).size)
                print("#field_present")
                print(Field().v)
                print("#while_present")
                print(count(Some(1)))
                print("#while_absent")
                print(count(None()))
                print("#guard_present")
                print(guard(Some(1), 1))
                print("#guard_absent")
                print(guard(None(), 1))
                print("#guard_not_reached")
                print(guard(None(), 5))
                print("#bare_present")
                bare(Some(1))
                print("#bare_absent")
                bare(None())

            """);

        Assert.Equal(new Dictionary<string, string>
        {
            ["generic_present"] = "1",
            ["generic_absent"] = ">right 2",
            ["generic_text"] = "one",
            ["base_present"] = "1",
            ["base_absent"] = ">right 2",
            ["field_present"] = "1",
            ["while_present"] = ">left >left 1",
            ["while_absent"] = ">left >right >left >right >left >right 2",
            ["guard_present"] = ">left one",
            ["guard_absent"] = ">left >right other",
            ["guard_not_reached"] = "other",
            ["bare_present"] = ">left",
            ["bare_absent"] = ">left >right",
        }, printed.ToDictionary(cell => cell.Key, cell => cell.Value.Trim().Replace('\n', ' ')));
    }

    /// <summary>
    /// The result has the left side's type although the right side has another one that fits it. C# types a
    /// conditional from both arms: of two tuples it kept only the element names they share, so
    /// <c>(p ?? fallback()).x</c> had no <c>x</c>.
    /// </summary>
    [Fact]
    public void TheResult_HasTheLeftSidesType_WhenTheRightSideHasAnotherThatFits()
    {
        var printed = Run("""
            class Base:
                n: int

                def __init__(self, n: int):
                    self.n = n

            class Derived(Base):
                def __init__(self):
                    super().__init__(5)

            def sizes() -> tuple[width: int, height: int]:
                return (width=3, height=4)

            def unnamed() -> tuple[int, int]:
                return (7, 8)

            def optional_sizes() -> tuple[width: int, height: int]?:
                return Some((width=3, height=4))

            def nested() -> tuple[tuple[width: int, height: int], int]:
                return ((width=3, height=4), 1)

            def whole() -> int:
                return 2

            def nullable() -> int | None:
                return 6

            def main():
                here: tuple[x: int, y: int]? = Some((x=1, y=2))
                gone: tuple[x: int, y: int]? = None()
                inner: tuple[tuple[x: int, y: int], int]? = None()
                number: float? = None()
                base: Base? = None()
                small: int? = None()
                print("#names")
                print((here ?? sizes()).x, (gone ?? sizes()).x)
                print("#names_from_none")
                print((here ?? unnamed()).y, (gone ?? unnamed()).y)
                print("#names_in_an_optional")
                print((here ?? optional_sizes()).unwrap().x, (gone ?? optional_sizes()).unwrap().x)
                print("#names_inside")
                print((inner ?? nested())[0].x)
                print("#wider_number")
                print(number ?? whole())
                print("#base_class")
                print((base ?? Derived()).n)
                print("#nullable")
                print(small ?? nullable())

            """);

        Assert.Equal(new Dictionary<string, string>
        {
            ["names"] = "1 3",
            ["names_from_none"] = "2 8",
            ["names_in_an_optional"] = "1 3",
            ["names_inside"] = "3",
            ["wider_number"] = "2.0",
            ["base_class"] = "5",
            ["nullable"] = "6",
        }, printed.ToDictionary(cell => cell.Key, cell => cell.Value.Trim()));
    }

    private sealed record Cell(
        string Id, Payload Payload, string Expression, Position Position, bool Present, string Trace, bool HasTwin);

    private static IEnumerable<Cell> Cells()
    {
        for (var p = 0; p < Payloads.Length; p++)
            for (var l = 0; l < Lefts.Length; l++)
                for (var r = 0; r < Rights.Length; r++)
                    for (var q = 0; q < Positions.Length; q++)
                        foreach (var present in new[] { true, false })
                        {
                            var name = Payloads[p].Name;
                            var once = new List<string>();
                            if (Lefts[l].Traced)
                                once.Add("left");
                            if (!present)
                                once.AddRange(Rights[r].AbsentTrace);
                            var throws = once.Contains("fail");
                            var trace = Enumerable.Repeat(once, throws ? 1 : Positions[q].Times).SelectMany(t => t);
                            yield return new Cell($"{p}_{l}_{r}_{q}_{(present ? "present" : "absent")}", Payloads[p],
                                string.Format(Lefts[l].Text, name) + " ?? " + string.Format(Rights[r].Text, name),
                                Positions[q], present, string.Join(" ", trace),
                                HasTwin: !(Rights[r].Hoists && Payloads[p].Type == "int"));
                        }
    }

    private static string TraceOf(string output)
        => string.Join(" ", output.Split('\n').Where(line => line.StartsWith('>')).Select(line => line[1..]));

    private static string BuildProgram(
        IEnumerable<Cell> cells, Func<string, string> optional, Func<string, string> some, string none)
    {
        var program = new StringBuilder("class Failed(Exception):\n    pass\n\n");
        foreach (var (name, type, _, fallback) in Payloads)
        {
            var slot = optional(type);
            program.Append($"class Box_{name}:\n    v: {slot}\n    def __init__(self, v: {slot}):\n        self.v = v\n\n");
            program.Append($"def left_{name}(v: {slot}) -> {slot}:\n    print(\">left\")\n    return v\n\n");
            program.Append($"def middle_{name}() -> {slot}:\n    print(\">middle\")\n    return {none}\n\n");
            program.Append($"def right_{name}() -> {type}:\n    print(\">right\")\n    return {fallback}\n\n");
            program.Append($"def only_{name}(v: list[{type}]) -> {type}:\n    return v[0]\n\n");
            program.Append($"def fail_{name}() -> {type}:\n    print(\">fail\")\n    raise Failed(\"ran\")\n\n");
        }

        var main = new StringBuilder("def main():\n");
        foreach (var (id, payload, expression, position, present, _, _) in cells)
        {
            var body = string.Format(position.Text, expression, payload.Type, payload.Fallback);
            program.Append($"def cell_{id}(p: {optional(payload.Type)}):\n    try:\n        {body}\n"
                + "    except Failed:\n        print(\"failed\")\n\n");
            main.Append($"    print(\"#{id}\")\n    cell_{id}({(present ? some(payload.Present) : none)})\n");
        }

        return program.Append(main).ToString();
    }

    /// <summary>What each cell printed, by the cell's id.</summary>
    private Dictionary<string, string> Run(string program)
    {
        var result = CompileAndExecute(program);
        Assert.True(result.Success, string.Join("\n", result.CompilationErrors.Take(5)) + result.StandardError);
        return result.StandardOutput.ReplaceLineEndings("\n")
            .Split('#', StringSplitOptions.RemoveEmptyEntries)
            .Select(cell => cell.Split('\n', 2))
            .ToDictionary(cell => cell[0], cell => cell[1]);
    }
}
