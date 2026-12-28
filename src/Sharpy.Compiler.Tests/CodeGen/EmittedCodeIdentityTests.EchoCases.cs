using FluentAssertions;
using Xunit;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The always-on cases of the leg <c>echo</c>: where the reads are put, and that every echo is still a program.</summary>
public partial class EmittedCodeIdentityTests
{
    private static readonly string Heard = """
        class C:
            f: int | None = None

            property get g(self) -> int:
                if self.f is None:
                    return 0
                return 1

        def h(x: int | None, ys: list[int]) -> int:
            for y in ys:
                if x is None:
                    return y
            z = x + 1 if x is not None else 0
            k = [q for q in ys if x is not None and x > q]
            return z

        """.ReplaceLineEndings("\n");

    [Theory]
    [InlineData("tested by Is in IfStatement that leaves, read behind it", "            return y\n        v_1 = x\n")]
    [InlineData("tested by Is in IfStatement that leaves, read behind it in a lambda", "            return y\n        v_1 = lambda: x\n")]
    [InlineData("tested by Is in IfStatement that leaves, read behind the ForStatement around it", "            return y\n    v_1 = x\n")]
    [InlineData("tested by Is in IfStatement that leaves, read first in its body", "        if x is None:\n            v_1 = x\n")]
    [InlineData("bound by for in ForStatement, read behind it", "            return y\n    v_1 = y\n")]
    [InlineData("bound by for in ForStatement, read last in its body", "            return y\n        v_1 = y\n")]
    [InlineData("bound by a comprehension in Assignment, read behind it", "x > q]\n    v_1 = q\n")]
    [InlineData("tested by Is (a member) in IfStatement that leaves, read in the member behind its accessor",
        "        return 1\n    property get v_2(self) -> int:\n        v_1 = self.f\n        return 1\n")]
    [InlineData("tested by Is in IfStatement that leaves, read in the member behind its function",
        "    return z\ndef v_2(x: int | None, ys: list[int]) -> int:\n    v_1 = x\n    return 1\n")]
    [InlineData("tested by IsNot in a conditional, read in its then branch in a lambda", "z = (x + 1 if len([lambda: x]) > 0 else x + 1) if x")]
    [InlineData("tested by IsNot in a conditional, read in its else branch", " else (0 if len([x]) > 0 else 0)\n")]
    [InlineData("tested by IsNot left of And, read right of it", "x is not None and len([x]) > 0 and x > q")]
    public void AnEcho_ReadsTheNameWhereItsTestEnds(string cell, string expected)
    {
        var echoes = ProgramVariants.Echoes(Heard, "heard").ToList();

        echoes.Select(e => e.Cell).Should().OnlyHaveUniqueItems().And.Contain(cell);
        echoes.Single(e => e.Cell == cell).Apply(Heard).Should().Contain(expected);
    }

    [Fact]
    public void AnEcho_OfAProgramThatParses_Parses()
    {
        var echoes = ProgramVariants.Echoes(Heard, "heard").ToList();
        echoes.Should().NotBeEmpty();
        echoes.Where(e => !new CompilerApi().Parse(e.Apply(Heard)).Success).Select(e => e.Cell).Should().BeEmpty();
        ProgramVariants.Echoes("def f(:\n", "broken").Should().BeEmpty();
    }
}
