using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The always-on cases of the leg <c>shapes</c>: what it is made of, and that a shape that was not made is red.</summary>
public partial class EmittedCodeIdentityTests
{
    [Fact]
    public void Shapes_HaveNamesOfTheirOwn_AndAnUnambiguousProgram()
    {
        var shapes = Shapes().ToList();
        shapes.Select(s => s.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => Regex.IsMatch(id, "^[a-z0-9-]+$"), "an id is a file name");
        shapes.Should().OnlyContain(s => s.Hangs.All(h => s.Phases.Contains(h)), "a stated hang must be a phase that runs");
        foreach (var shape in shapes)
        {
            // A base class outside the project is found by its simple name: with two of one name the outcome would hang on an order.
            shape.Outside.Values.SelectMany(t => Regex.Matches(t, @"^(?:class|enum|struct|interface|union) (\w+)", RegexOptions.Multiline))
                .Select(m => m.Groups[1].Value).Should().OnlyHaveUniqueItems(shape.Id);
        }
    }

    [Fact]
    public void HostileDirectories_HoldEverySeparatorOfTheTypeCodec_AndNoneIsMadeWhereItIsIllegal()
    {
        var names = HostileDirectories.Select(d => d.Name).ToList();
        foreach (var separator in new[] { ",", "[", "]", "(", ")", "|", "!", "@", "->", ":" })
        {
            names.Should().Contain(n => n.Contains(separator, StringComparison.Ordinal));
            CodecSeparator.IsMatch($"/tmp/a{separator}b/c").Should().BeTrue(separator);
        }

        CodecSeparator.IsMatch("/tmp/plain-1_a.b/c").Should().BeFalse();
        CodecSeparator.IsMatch(@"C:\Users\plain").Should().BeFalse("a drive is no separator");
        if (OperatingSystem.IsWindows())
            ShapeInputs().Should().NotContain(i => i.Id.StartsWith("shapes/path-arrow", StringComparison.Ordinal));
        ShapeInputs().Should().Contain(i => i.Id == "shapes/path-plain-call/edited");
    }

    [Fact]
    public void TheShapeAssembly_IsTheSameEachTime()
    {
        BuildShapeAssembly().Should().Equal(BuildShapeAssembly());
    }

    [Theory]
    [InlineData("def main():\n    print(1)\n", "lib.spy", "")]
    [InlineData("def main():\n    print(1)\n", "main.spy", "served lib.spy from the cache, and it should be main.spy")]
    [InlineData("def main():\n    print(nope)\n", "lib.spy", "the first build failed: SPY0200 Undefined identifier 'nope'")]
    public void AShapeThatWasNotMade_IsRed_WhateverTheInputAllows(string main, string served, string expected)
    {
        using var workspace = new Workspace();
        var directory = Path.Combine(workspace.Sources, "given");
        Directory.CreateDirectory(directory);
        string[] sources = [Path.Combine(directory, "lib.spy"), Path.Combine(directory, "main.spy")];
        File.WriteAllText(sources[0], "x: int = 1\n");
        File.WriteAllText(sources[1], main);
        var input = new Input("given", "g", MustEmit: false, Configuration.Default with { Namespace = "Shaped" }, (passed, ws) =>
            BuildAgain(() => ProjectOf(directory, "main.spy", [.. sources], passed, ws), [CoreReference, StdlibReference], passed, ws,
                edit: () => File.AppendAllText(sources[1], "\n# edited\n"), served: [served])) with
        { MayFail = true, MayReuse = true };

        var recorded = RunInput(input, workspace).Recorded;

        if (expected.Length == 0)
            recorded.Failures.Should().BeEmpty();
        else
            recorded.Failures.Should().ContainSingle().Which.Should().StartWith(expected);
    }

    [Fact]
    public void AnExceptionOfTheHarness_IsRed_WhateverTheInputAllows()
    {
        using var workspace = new Workspace();
        var input = ShapeInputs().First(i => i.Id == "shapes/path-plain-call/cold");
        RunInput(input, workspace).Recorded.Failures.Should().BeEmpty();

        // The same shape a second time, with a directory where its source should be written.
        var source = Path.Combine(workspace.Sources, input.Id, "plain", "lib.spy");
        File.Delete(source);
        Directory.CreateDirectory(source);

        RunInput(input, workspace).Recorded.Failures.Should().ContainSingle().Which.Should().StartWith("threw System.UnauthorizedAccessException");
    }
}
